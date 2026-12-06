using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KitapCell.Infrastructure.P2p;

/// <summary>
/// Etkin ortak kütüphaneleri arka planda periyodik olarak eşler; "Tüm dosyaları çevrimdışı tut"
/// açık olan alanlarda eksik e-kitapları otomatik indirir.
/// </summary>
public sealed class P2pBackgroundSyncService(
    IServiceScopeFactory scopes,
    IConfiguration config,
    ILogger<P2pBackgroundSyncService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (config.GetValue<bool>("KitapCell:DisableP2pBackground"))
            return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken); }
            catch (OperationCanceledException) { break; }

            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<KitapCellDbContext>();
                var p2p = scope.ServiceProvider.GetRequiredService<P2pSyncService>();

                var spaces = await db.SharedSpaces.AsNoTracking()
                    .Where(s => s.IsActive)
                    .Select(s => new { s.Id, s.KeepAllFilesOffline })
                    .ToListAsync(stoppingToken);

                foreach (var s in spaces)
                {
                    await p2p.SyncSpaceAsync(s.Id, null, stoppingToken);
                    if (s.KeepAllFilesOffline)
                        await p2p.DownloadAllFilesAsync(s.Id, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                log.LogDebug(ex, "Arka plan P2P eşitleme turu hata verdi.");
            }
        }
    }
}
