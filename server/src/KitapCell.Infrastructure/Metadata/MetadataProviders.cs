using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using KitapCell.Application.Catalog;
using KitapCell.Domain;
using Microsoft.Extensions.Logging;

namespace KitapCell.Infrastructure.Metadata;

internal static partial class MetadataText
{
    [GeneratedRegex(@"\d{4}")]
    private static partial Regex YearRegex();

    public static int? Year(string? date)
    {
        if (date is null) return null;
        var m = YearRegex().Match(date);
        return m.Success ? int.Parse(m.Value) : null;
    }

    public static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
}

/// <summary>Open Library "books" API'si. Anahtar gerektirmez.</summary>
public sealed class OpenLibraryProvider(HttpClient http, ILogger<OpenLibraryProvider> log) : IMetadataProvider
{
    public MetadataSource Source => MetadataSource.OpenLibrary;

    public async Task<BookMetadata?> LookupAsync(string isbn13, CancellationToken ct)
    {
        try
        {
            var doc = await http.GetFromJsonAsync<JsonElement>(
                $"https://openlibrary.org/api/books?bibkeys=ISBN:{isbn13}&format=json&jscmd=data", ct);
            if (!doc.TryGetProperty($"ISBN:{isbn13}", out var b)) return null;

            var title = MetadataText.Str(b, "title");
            if (string.IsNullOrWhiteSpace(title)) return null;

            var authors = b.TryGetProperty("authors", out var a) && a.ValueKind == JsonValueKind.Array
                ? a.EnumerateArray().Select(x => MetadataText.Str(x, "name")).OfType<string>().ToList()
                : [];
            var publisher = b.TryGetProperty("publishers", out var p) && p.ValueKind == JsonValueKind.Array && p.GetArrayLength() > 0
                ? MetadataText.Str(p[0], "name")
                : null;
            var cover = b.TryGetProperty("cover", out var c) ? MetadataText.Str(c, "large") ?? MetadataText.Str(c, "medium") : null;

            return new BookMetadata(Source, isbn13, title, MetadataText.Str(b, "subtitle"), authors, publisher,
                MetadataText.Year(MetadataText.Str(b, "publish_date")), MetadataText.Int(b, "number_of_pages"),
                null, null, cover);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            log.LogWarning(ex, "Open Library sorgusu başarısız: {Isbn}", isbn13);
            return null;
        }
    }
}

/// <summary>Google Books. Türkçe yayınlarda Open Library'nin eksik kaldığı yerde yedek.</summary>
public sealed class GoogleBooksProvider(HttpClient http, ILogger<GoogleBooksProvider> log) : IMetadataProvider
{
    public MetadataSource Source => MetadataSource.GoogleBooks;

    public async Task<BookMetadata?> LookupAsync(string isbn13, CancellationToken ct)
    {
        try
        {
            var doc = await http.GetFromJsonAsync<JsonElement>(
                $"https://www.googleapis.com/books/v1/volumes?q=isbn:{isbn13}", ct);
            if (!doc.TryGetProperty("items", out var items) || items.GetArrayLength() == 0) return null;
            var v = items[0].GetProperty("volumeInfo");

            var title = MetadataText.Str(v, "title");
            if (string.IsNullOrWhiteSpace(title)) return null;

            var authors = v.TryGetProperty("authors", out var a) && a.ValueKind == JsonValueKind.Array
                ? a.EnumerateArray().Select(x => x.GetString()).OfType<string>().ToList()
                : [];
            var cover = v.TryGetProperty("imageLinks", out var img) ? MetadataText.Str(img, "thumbnail") : null;

            return new BookMetadata(Source, isbn13, title, MetadataText.Str(v, "subtitle"), authors,
                MetadataText.Str(v, "publisher"), MetadataText.Year(MetadataText.Str(v, "publishedDate")),
                MetadataText.Int(v, "pageCount"), MetadataText.Str(v, "description"),
                MetadataText.Str(v, "language"), cover?.Replace("http://", "https://"));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or KeyNotFoundException)
        {
            log.LogWarning(ex, "Google Books sorgusu başarısız: {Isbn}", isbn13);
            return null;
        }
    }
}
