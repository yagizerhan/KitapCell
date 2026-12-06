using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using KitapCell.Domain;
using SkiaSharp;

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
                FileFormat.Cbz => ReadCbz(path),
                FileFormat.Pdf => ReadPdf(path),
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
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = s.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > MaxEntryBytes) return null;
            ms.Write(buffer, 0, read);
        }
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
        var roles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var meta in metas.Where(x => (string?)x.Attribute("property") == "role"))
            roles.TryAdd(((string?)meta.Attribute("refines"))?.TrimStart('#') ?? "", meta.Value.Trim());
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
            decimal.TryParse((string?)seq?.Attribute("number"), NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null,
            info.Elements().Where(e => e.Name.LocalName == "genre").Select(e => e.Value.Trim()).Where(v => v.Length is > 0 and <= 60).Take(5).ToList(),
            cover);
    }

    private static EbookMetadata? ReadCbz(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        string? title = null, description = null, publisher = null, language = null, series = null;
        int? year = null;
        decimal? seriesIndex = null;
        var authors = new List<string>();
        var subjects = new List<string>();

        if (ReadEntry(zip, "ComicInfo.xml") is { } xmlBytes)
        {
            try
            {
                var doc = LoadXml(new MemoryStream(xmlBytes));
                var root = doc.Root;
                string? Val(string name) => root?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value.Trim() is { Length: > 0 } v ? v : null;
                title = Val("Title");
                if (Val("Writer") is { } writer)
                    authors.AddRange(writer.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct());
                description = Val("Summary");
                publisher = Val("Publisher");
                if (int.TryParse(Val("Year"), out var y) && y is >= 1000 and <= 3000) year = y;
                language = Val("LanguageISO");
                series = Val("Series");
                if (decimal.TryParse(Val("Number"), NumberStyles.Number, CultureInfo.InvariantCulture, out var si)) seriesIndex = si;
                foreach (var field in new[] { Val("Genre"), Val("Tags") })
                {
                    if (field is null) continue;
                    foreach (var s in field.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        if (s.Length is > 0 and <= 60 && !subjects.Contains(s, StringComparer.OrdinalIgnoreCase) && subjects.Count < 10)
                            subjects.Add(s);
                }
            }
            catch (XmlException) { /* ComicInfo bozuksa kapakla devam et */ }
        }

        EbookCover? cover = null;
        var firstImg = zip.Entries
            .Where(e => !e.FullName.EndsWith('/') && !e.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
                        && !Path.GetFileName(e.FullName).StartsWith('.'))
            .Select(e => new { e.FullName, Mime = ImageMime(e.FullName) })
            .Where(x => x.Mime is not null)
            .OrderBy(x => x.FullName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        if (firstImg is not null && ReadEntry(zip, firstImg.FullName) is { } imgBytes)
            cover = new EbookCover(imgBytes, firstImg.Mime!);

        if (cover is null && title is null && authors.Count == 0) return null;
        return new EbookMetadata(title ?? "", authors, language, description, publisher, year, null, series, seriesIndex, subjects, cover);
    }

    private static string? ImageMime(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => null
    };

    private static EbookMetadata? ReadPdf(string path)
    {
        const int headLimit = 2 * 1024 * 1024;
        const int tailLimit = 512 * 1024;
        using var fs = File.OpenRead(path);
        var len = fs.Length;
        var headLen = (int)Math.Min(len, headLimit);
        var head = new byte[headLen];
        fs.ReadExactly(head, 0, headLen);
        var headText = Encoding.Latin1.GetString(head);
        var infoText = headText;

        if (len > headLimit)
        {
            var tailLen = (int)Math.Min(len - headLimit, tailLimit);
            var tail = new byte[tailLen];
            fs.Seek(len - tailLen, SeekOrigin.Begin);
            fs.ReadExactly(tail, 0, tailLen);
            infoText = headText + "\n" + Encoding.Latin1.GetString(tail);
        }

        string? title = null, description = null, language = null;
        int? year = null;
        var authors = new List<string>();
        var subjects = new List<string>();

        // 1. XMP metadata (UTF-8 XML bloğu)
        var xmpStart = infoText.IndexOf("<x:xmpmeta", StringComparison.OrdinalIgnoreCase);
        var xmpEnd = xmpStart >= 0 ? infoText.IndexOf("</x:xmpmeta>", xmpStart, StringComparison.OrdinalIgnoreCase) : -1;
        if (xmpStart >= 0 && xmpEnd > xmpStart)
        {
            try
            {
                var xmpXml = infoText[xmpStart..(xmpEnd + "</x:xmpmeta>".Length)];
                var xdoc = LoadXml(new MemoryStream(Encoding.UTF8.GetBytes(xmpXml)));
                string? XmpFirst(string localName)
                {
                    var el = xdoc.Descendants().FirstOrDefault(e => e.Name.LocalName == localName);
                    if (el is null) return null;
                    var li = el.Descendants().FirstOrDefault(e => e.Name.LocalName == "li")?.Value.Trim();
                    var val = string.IsNullOrWhiteSpace(li) ? el.Value.Trim() : li;
                    return string.IsNullOrWhiteSpace(val) ? null : val;
                }
                List<string> XmpList(string localName)
                {
                    var el = xdoc.Descendants().FirstOrDefault(e => e.Name.LocalName == localName);
                    if (el is null) return [];
                    var lis = el.Descendants().Where(e => e.Name.LocalName == "li").Select(e => e.Value.Trim()).Where(v => v.Length > 0).ToList();
                    if (lis.Count > 0) return lis;
                    var v = el.Value.Trim();
                    return v.Length > 0 ? [v] : [];
                }
                title = XmpFirst("title");
                authors.AddRange(XmpList("creator"));
                description = XmpFirst("description");
                language = XmpFirst("language");
                subjects.AddRange(XmpList("subject").Where(v => v.Length <= 60).Distinct().Take(10));
                if (XmpFirst("CreateDate") is { } cd && Regex.Match(cd, @"\d{4}") is { Success: true } ym)
                    year = int.Parse(ym.Value);
            }
            catch (XmlException) { /* XMP bozuksa Info dictionary ile devam et */ }
        }

        // 2. PDF Info Dictionary (/Title, /Author, /Subject, /CreationDate)
        title ??= ReadPdfInfoField(infoText, "Title");
        if (authors.Count == 0 && ReadPdfInfoField(infoText, "Author") is { } authorField)
            authors.AddRange(authorField.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct());
        description ??= ReadPdfInfoField(infoText, "Subject");
        if (year is null && ReadPdfInfoField(infoText, "CreationDate") is { } dateField
            && Regex.Match(dateField, @"(?:19|20)\d{2}") is { Success: true } dm)
            year = int.Parse(dm.Value);

        // 3. Gömülü ilk kapak JPEG'i
        var cover = ExtractPdfCover(head, headText);
        if (cover is null && title is null && authors.Count == 0 && description is null) return null;
        return new EbookMetadata(title ?? "", authors, language, description, null, year, null, null, null, subjects, cover);
    }

    private static string? ReadPdfInfoField(string text, string key)
    {
        var m = Regex.Match(text, $@"/{Regex.Escape(key)}\s*(?=[\(<])");
        if (!m.Success) return null;
        var pos = m.Index + m.Length;
        if (pos >= text.Length) return null;
        if (text[pos] == '(')
        {
            var bytes = new List<byte>();
            var depth = 0;
            for (var i = pos; i < text.Length; i++)
            {
                var ch = text[i];
                if (ch == '\\' && i + 1 < text.Length)
                {
                    var next = text[++i];
                    switch (next)
                    {
                        case 'n': bytes.Add((byte)'\n'); break;
                        case 'r': bytes.Add((byte)'\r'); break;
                        case 't': bytes.Add((byte)'\t'); break;
                        case 'b': bytes.Add((byte)'\b'); break;
                        case 'f': bytes.Add((byte)'\f'); break;
                        case '(' or ')' or '\\': bytes.Add((byte)next); break;
                        case >= '0' and <= '7':
                            var oct = new StringBuilder().Append(next);
                            for (var k = 0; k < 2 && i + 1 < text.Length && text[i + 1] is >= '0' and <= '7'; k++)
                                oct.Append(text[++i]);
                            bytes.Add((byte)Convert.ToInt32(oct.ToString(), 8));
                            break;
                        default: bytes.Add((byte)next); break;
                    }
                    continue;
                }
                if (ch == '(') { if (depth++ > 0) bytes.Add((byte)'('); }
                else if (ch == ')') { if (--depth == 0) break; bytes.Add((byte)')'); }
                else bytes.Add((byte)ch);
            }
            return DecodePdfBytes([.. bytes]);
        }
        if (text[pos] == '<')
        {
            var end = text.IndexOf('>', pos + 1);
            if (end < 0) return null;
            var hex = Regex.Replace(text[(pos + 1)..end], @"\s+", "");
            if (hex.Length % 2 == 1) hex += "0";
            try { return DecodePdfBytes(Convert.FromHexString(hex)); }
            catch (FormatException) { return null; }
        }
        return null;
    }

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static string? DecodePdfBytes(byte[] bytes)
    {
        if (bytes.Length == 0) return null;
        string s;
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            s = Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            s = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        else
        {
            try { s = StrictUtf8.GetString(bytes); }
            catch (DecoderFallbackException) { s = Encoding.Latin1.GetString(bytes); }
        }
        s = s.Trim('\0', ' ', '\t', '\r', '\n');
        return s.Length > 0 ? s : null;
    }

    private static EbookCover? ExtractPdfCover(byte[] head, string latin1)
    {
        var idx = 0;
        while (idx < latin1.Length)
        {
            var streamPos = latin1.IndexOf("stream", idx, StringComparison.Ordinal);
            if (streamPos < 0) break;
            var lookbackStart = Math.Max(0, streamPos - 1024);
            var dictText = latin1[lookbackStart..streamPos];
            var dictOpen = dictText.LastIndexOf("<<", StringComparison.Ordinal);
            if (dictOpen >= 0)
            {
                var dict = dictText[dictOpen..];
                if (Regex.IsMatch(dict, @"/Subtype\s*/Image\b") && Regex.IsMatch(dict, @"/DCTDecode\b"))
                {
                    var dataStart = streamPos + 6;
                    if (dataStart < head.Length && head[dataStart] == '\r') dataStart++;
                    if (dataStart < head.Length && head[dataStart] == '\n') dataStart++;
                    if (dataStart + 4 < head.Length && head[dataStart] == 0xFF && head[dataStart + 1] == 0xD8 && head[dataStart + 2] == 0xFF)
                    {
                        var endStream = latin1.IndexOf("endstream", dataStart, StringComparison.Ordinal);
                        var maxEnd = endStream > dataStart ? Math.Min(endStream, head.Length) : head.Length;
                        var lenMatch = Regex.Match(dict, @"/Length\s+(\d+)\b");
                        byte[]? candidate = null;
                        if (lenMatch.Success && int.TryParse(lenMatch.Groups[1].Value, out var len)
                            && len is >= 1024 and <= 5 * 1024 * 1024 && dataStart + len <= head.Length)
                        {
                            candidate = head[dataStart..(dataStart + len)];
                        }
                        else if (endStream > dataStart && maxEnd - dataStart is >= 1024 and <= 5 * 1024 * 1024)
                        {
                            var end = maxEnd;
                            while (end > dataStart + 2 && head[end - 1] is (byte)'\r' or (byte)'\n' or (byte)' ') end--;
                            candidate = head[dataStart..end];
                        }
                        if (candidate is not null && IsValidCoverJpeg(candidate))
                            return new EbookCover(candidate, "image/jpeg");
                    }
                }
            }
            idx = streamPos + 6;
        }
        return null;
    }

    private static bool IsValidCoverJpeg(byte[] bytes)
    {
        if (bytes.Length < 1024 || bytes[0] != 0xFF || bytes[1] != 0xD8 || bytes[2] != 0xFF) return false;
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat != SKEncodedImageFormat.Jpeg) return false;
        var (w, h) = (codec.Info.Width, codec.Info.Height);
        if (w < 100 || h < 100 || (long)w * h > 25_000_000) return false;
        var ratio = w / (double)h;
        return ratio is >= 0.3 and <= 3.0;
    }
}
