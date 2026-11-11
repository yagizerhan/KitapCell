using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KitapCell.Infrastructure.Data;

/// <summary>
/// Her bağlantı açılışında SQLite ayarları. WAL kipinde <c>synchronous=NORMAL</c> güvenlidir (elektrik kesintisinde
/// en fazla son işlem kaybolur, veritabanı bozulmaz) ve her yazmada diske zorla yazmayı (fsync) kaldırdığı için yazmalar
/// belirgin hızlanır. Geçici sıralama tabloları bellekte tutulur.
/// <para>
/// Önbellek: varsayılan sayfa önbelleği bağlantı başına 2 MB; veritabanı bundan büyüyünce (20 bin kitap, 60 bin ödünç ≈ 30 MB)
/// birleştirmeli sorgular aynı sayfaları diskten tekrar tekrar okur. Ölçüm (yıllık rapor): 2 MB 1980 ms, 4 MB 930 ms, 16 MB 290 ms.
/// mmap de aynı kazancı verdi ama Windows'ta diğer sorgularda fark yaratmadı; bağlantı başına 16 MB seçildi.
/// </para>
/// </summary>
public sealed class SqlitePragmas : DbConnectionInterceptor
{
    private const long CachePages = -16000; // KB cinsinden: bağlantı başına 16 MB
    private const string Sql = "PRAGMA synchronous=NORMAL; PRAGMA temp_store=MEMORY; PRAGMA cache_size=-16000;";

    // Havuzdaki bağlantı her açılışta yeniden ayarlanmasın: ayarlar fiziksel bağlantıda kalıcıdır;
    // cache_size zaten ayarlıysa diğerleri de ayarlıdır (tek küçük sorgu).
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var check = connection.CreateCommand();
        check.CommandText = "PRAGMA cache_size;";
        if (Convert.ToInt64(check.ExecuteScalar() ?? 0L) == CachePages) return;
        using var cmd = connection.CreateCommand();
        cmd.CommandText = Sql;
        cmd.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var check = connection.CreateCommand();
        check.CommandText = "PRAGMA cache_size;";
        if (Convert.ToInt64(await check.ExecuteScalarAsync(cancellationToken) ?? 0L) == CachePages) return;
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = Sql;
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
