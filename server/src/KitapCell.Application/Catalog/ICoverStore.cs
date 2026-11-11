namespace KitapCell.Application.Catalog;

/// <summary>Kapak görsellerini veri klasöründe saklar. Yollar veri klasörüne göre görelidir.</summary>
public interface ICoverStore
{
    /// <summary>İzin verilen kapak sunucusundan indirir; olmazsa null (kitap kaydı yine de yapılır).</summary>
    Task<string?> DownloadAsync(int editionId, string url, CancellationToken ct);

    /// <summary>Yüklenen görseli kaydeder. Tür veya boyut uygun değilse <see cref="InvalidDataException"/>.</summary>
    Task<string> SaveAsync(int editionId, Stream content, string contentType, CancellationToken ct);

    /// <summary>Göreli yolu tam yola çevirir; dosya yoksa null.</summary>
    string? Resolve(string? relativePath);

    /// <summary>
    /// Kapağın verilen genişlikte JPEG küçük resmi (ilk istekte üretilip saklanır). Görsel çözülemezse asıl dosya döner.
    /// </summary>
    Task<string?> ThumbnailAsync(int editionId, string? relativePath, int width, CancellationToken ct);
}
