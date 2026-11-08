using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KitapCell.Infrastructure;

/// <summary>Günde bir otomatik yedek; son 7'si tutulur. Son otomatik yedek 24 saatten yeniyse bekler.</summary>
public sealed class AutoBackupService(BackupService backups, TimeProvider clock, ILogger<AutoBackupService> log) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);
    public const int Keep = 7;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Açılışı yavaşlatmamak için biraz bekle.
        try { await Task.Delay(TimeSpan.FromMinutes(2), clock, stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            var last = backups.List().Where(b => b.Kind == "auto").Select(b => b.CreatedAt).DefaultIfEmpty(DateTimeOffset.MinValue).Max();
            var due = last + Interval;
            var now = clock.GetUtcNow();
            if (due <= now)
            {
                try
                {
                    var b = await backups.CreateAsync("auto", stoppingToken);
                    backups.Prune("auto", Keep);
                    log.LogInformation("Otomatik yedek alındı: {Name}", b.Name);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    log.LogError(ex, "Otomatik yedek alınamadı");
                }
                due = clock.GetUtcNow() + Interval;
            }
            try { await Task.Delay(due - clock.GetUtcNow(), clock, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
