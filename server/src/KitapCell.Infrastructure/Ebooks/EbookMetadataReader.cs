using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using KitapCell.Domain;

namespace KitapCell.Infrastructure.Ebooks;

public sealed record EbookCover(byte[] Bytes, string ContentType);

/// <summary>E-kitabın içinden okunan bilgiler. Eksik alanlar boş kalır; ad bulunamazsa dosya adı kullanılır.</summary>
public sealed record EbookMetadata(
    string Title,
    IReadOnlyList<string> Authors,
    string? Language,
    string? Description,
    string? Publisher,
    int? Year,
    string? Isbn,
    string? Series,
    decimal? SeriesIndex,
    IReadOnlyList<string> Subjects,
    EbookCover? Cover);

/// <summary>
/// EPUB (OPF: Dublin Core + Calibre/EPUB3 seri bilgisi + kapak) ve FB2 (title-info + kapak) bilgilerini okur.
/// PDF, MOBI ve CBZ için ad dosya adından çıkarılır ("Yazar - Kitap Adı.pdf" biçimi tanınır).
/// Kötü niyetli dosyaya karşı: XML'de DTD kapalı, zip girdileri boyut sınırıyla okunur.
/// </summary>
public static class EbookMetadataReader
{
    private const long MaxEntryBytes = 10 * 1024 * 1024;

    public static EbookMetadata Read(string path, FileFormat format, string? originalName = null)
    {
        var fallback = FromFileName(originalName ?? Path.GetFileName(path));
        try
        {
            var meta = format switch
            {
                FileFormat.Epub => ReadEpub(path),
                // FB2 düz XML; bilgiler başta ama kapak sonda (base64). Çok büyük dosyayı belleğe almayalım.
                FileFormat.Fb2 => new FileInfo(path).Length <= MaxEntryBytes * 5 ? ReadFb2(File.ReadAllBytes(path)) : null,
                FileFormat.Fbz => ReadFbz(path),
                _ => null
            };
            if (meta is null) return fallback;
            return meta with
            {
                Title = string.IsNullOrWhiteSpace(meta.Title) ? fallback.Title : meta.Title,
                Authors = meta.Authors.Count > 0 ? meta.Authors : fallback.Authors
            };
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or IOException or FormatException or ArgumentException or OverflowException)
        {
            return fallback;
        }
    }

    /// <summary>"Sabahattin Ali - Kürk Mantolu Madonna.epub" → yazar + ad; ayraç yoksa sadece ad.</summary>
    public static EbookMetadata FromFileName(string fileName)
    {
        var name = fileName;
        foreach (var ext in new[] { ".fb2.zip", ".epub", ".pdf", ".azw3", ".azw", ".mobi", ".cbz", ".fb2", ".fbz", ".zip" })
            if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) { name = name[..^ext.Length]; break; }
        name = Regex.Replace(name.Replace('_', ' '), @"\s+", " ").Trim();
        var parts = name.Split(" - ", 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0
            ? new EbookMetadata(parts[1], [parts[0]], null, null, null, null, null, null, null, [], null)
            : new EbookMetadata(name.Length > 0 ? name : "Adsız", [], null, null, null, null, null, null, null, [], null);
    }

    private static XDocument LoadXml(Stream s)
    {
        using var reader = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        return XDocument.Load(reader);
    }

    private static byte[]? ReadEntry(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name) ?? zip.Entries.FirstOrDefault(e => e.FullName.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (entry is null || entry.Length > MaxEntryBytes) return null;
        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static EbookMetadata? ReadEpub(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var container = ReadEntry(zip, "META-INF/container.xml");
        if (container is null) return null;
        var opfPath = LoadXml(new MemoryStream(container)).Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")
            ?.Attribute("full-path")?.Value;
        if (opfPath is null) return null;
        var opfBytes = ReadEntry(zip, opfPath);
        if (opfBytes is null) return null;
        var opf = LoadXml(new MemoryStream(opfBytes));
        var md = opf.Descendants().FirstOrDefault(e => e.Name.LocalName == "metadata");
        if (md is null) return null;

        string? Dc(string name) => md.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() is { Length: > 0 } v ? v : null;
        var metas = md.Elements().Where(e => e.Name.LocalName == "meta").ToList();
        string? Meta(string name) => metas.FirstOrDefault(m => (string?)m.Attribute("name") == name)?.Attribute("content")?.Value;

        // Yazarlar: dc:creator; EPUB3'te rolü ayrı meta ile verilir, aut olmayanları (çevirmen vb.) ele.
        var roles = metas.Where(m => (string?)m.Attribute("property") == "role")
            .ToDictionary(m => ((string?)m.Attribute("refines"))?.TrimStart('#') ?? "", m => m.Value.Trim(), StringComparer.Ordinal);
        var authors = md.Elements().Where(e => e.Name.LocalName == "creator")
            .Where(e =>
            {
                var role = e.Attributes().FirstOrDefault(a => a.Name.LocalName == "role")?.Value
                           ?? (e.Attribute("id") is { } id && roles.TryGetValue(id.Value, out var r) ? r : null);
                return role is null or "aut";
            })
            .Select(e => e.Value.Trim()).Where(v => v.Length > 0).Distinct().ToList();

        var isbn = md.Elements().Where(e => e.Name.LocalName == "identifier")
            .Select(e => Regex.Replace(e.Value, "^(urn:)?isbn:?", "", RegexOptions.IgnoreCase).Trim())
            .Select(KitapCell.Application.Catalog.Isbn.Normalize).FirstOrDefault(v => v is not null);
        var date = Dc("date");
        int? year = date is not null && Regex.Match(date, @"\d{4}") is { Success: true } m ? int.Parse(m.Value) : null;

        // Seri: Calibre (calibre:series) ya da EPUB3 belongs-to-collection.
        var series = Meta("calibre:series");
        var seriesIndexText = Meta("calibre:series_index");
        var collection = metas.FirstOrDefault(x => (string?)x.Attribute("property") == "belongs-to-collection");
        if (series is null && collection is not null)
        {
            series = collection.Value.Trim();
            var cid = (string?)collection.Attribute("id");
            seriesIndexText = metas.FirstOrDefault(x => (string?)x.Attribute("property") == "group-position" && (string?)x.Attribute("refines") == $"#{cid}")?.Value;
        }
        decimal? seriesIndex = decimal.TryParse(seriesIndexText, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var si) ? si : null;

        var subjects = md.Elements().Where(e => e.Name.LocalName == "subject").Select(e => e.Value.Trim())
            .Where(v => v.Length is > 0 and <= 60).Distinct().Take(10).ToList();

        // Kapak: EPUB3 properties="cover-image" ya da EPUB2 <meta name="cover" content="id">.
        var manifest = opf.Descendants().Where(e => e.Name.LocalName == "item").ToList();
        var coverId = Meta("cover");
        var coverItem = manifest.FirstOrDefault(i => ((string?)i.Attribute("properties"))?.Split(' ').Contains("cover-image") == true)
                        ?? manifest.FirstOrDefault(i => coverId is not null && (string?)i.Attribute("id") == coverId);
        EbookCover? cover = null;
        if (coverItem?.Attribute("href")?.Value is { } href && (string?)coverItem.Attribute("media-type") is "image/jpeg" or "image/png" or "image/webp")
        {
            var baseDir = Path.GetDirectoryName(opfPath)?.Replace('\\', '/') ?? "";
            var coverPath = string.IsNullOrEmpty(baseDir) ? Uri.UnescapeDataString(href) : $"{baseDir}/{Uri.UnescapeDataString(href)}";
            if (ReadEntry(zip, NormalizeZipPath(coverPath)) is { } bytes)
                cover = new EbookCover(bytes, (string)coverItem.Attribute("media-type")!);
        }

        var description = Dc("description");
        if (description is not null) description = Regex.Replace(Regex.Replace(description, "<[^>]+>", " "), @"\s+", " ").Trim();

        return new EbookMetadata(Dc("title") ?? "", authors, Dc("language"), description, Dc("publisher"), year, isbn,
            series, seriesIndex, subjects, cover);
    }

    private static string NormalizeZipPath(string p)
    {
        var stack = new Stack<string>();
        foreach (var part in p.Split('/'))
        {
            if (part is "" or ".") continue;
            if (part == "..") { if (stack.Count > 0) stack.Pop(); }
            else stack.Push(part);
        }
        return string.Join('/', stack.Reverse());
    }

    private static EbookMetadata? ReadFbz(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".fb2", StringComparison.OrdinalIgnoreCase));
        return entry is null ? null : ReadEntry(zip, entry.FullName) is { } bytes ? ReadFb2(bytes) : null;
    }

    private static EbookMetadata? ReadFb2(byte[] bytes)
    {
        var doc = LoadXml(new MemoryStream(bytes));
        var info = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "title-info");
        if (info is null) return null;
        string? Child(XElement? e, string name) => e?.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value.Trim() is { Length: > 0 } v ? v : null;
        var authors = info.Elements().Where(e => e.Name.LocalName == "author")
            .Select(a => string.Join(' ', new[] { Child(a, "first-name"), Child(a, "middle-name"), Child(a, "last-name") }.Where(x => x is not null)))
            .Where(n => n.Length > 0).ToList();
        var seq = info.Elements().FirstOrDefault(e => e.Name.LocalName == "sequence");
        var date = Child(info, "date");
        EbookCover? cover = null;
        var coverHref = info.Descendants().FirstOrDefault(e => e.Name.LocalName == "coverpage")?.Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "image")?.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value.TrimStart('#');
        if (coverHref is not null)
        {
            var binary = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "binary" && (string?)e.Attribute("id") == coverHref);
            var type = (string?)binary?.Attribute("content-type");
            if (binary is not null && type is "image/jpeg" or "image/png")
                cover = new EbookCover(Convert.FromBase64String(binary.Value.Trim()), type!);
        }
        return new EbookMetadata(Child(info, "book-title") ?? "", authors, Child(info, "lang"),
            Child(info, "annotation") is { } ann ? Regex.Replace(ann, @"\s+", " ") : null, null,
            date is not null && Regex.Match(date, @"\d{4}") is { Success: true } m ? int.Parse(m.Value) : null, null,
            (string?)seq?.Attribute("name"),
            decimal.TryParse((string?)seq?.Attribute("number"), out var n) ? n : null,
            info.Elements().Where(e => e.Name.LocalName == "genre").Select(e => e.Value.Trim()).Where(v => v.Length is > 0 and <= 60).Take(5).ToList(),
            cover);
    }
}
