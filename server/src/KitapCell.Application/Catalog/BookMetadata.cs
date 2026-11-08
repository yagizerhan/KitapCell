using KitapCell.Domain;

namespace KitapCell.Application.Catalog;

public sealed record BookMetadata(
    MetadataSource Source,
    string Isbn13,
    string Title,
    string? Subtitle,
    IReadOnlyList<string> Authors,
    string? Publisher,
    int? PublishedYear,
    int? PageCount,
    string? Description,
    string? Language,
    string? CoverUrl);

/// <summary>Dış kaynaktan ISBN ile kitap bilgisi. Bulamazsa null, ağ hatasında da null (çökmez).</summary>
public interface IMetadataProvider
{
    MetadataSource Source { get; }
    Task<BookMetadata?> LookupAsync(string isbn13, CancellationToken ct);
}

/// <summary>Sağlayıcıları sırayla dener: önce Open Library, bulunamazsa Google Books.</summary>
public sealed class MetadataLookup(IEnumerable<IMetadataProvider> providers)
{
    public async Task<BookMetadata?> LookupAsync(string isbn13, CancellationToken ct)
    {
        foreach (var provider in providers.OrderBy(p => p.Source))
        {
            var result = await provider.LookupAsync(isbn13, ct);
            if (result is not null) return result;
        }
        return null;
    }
}
