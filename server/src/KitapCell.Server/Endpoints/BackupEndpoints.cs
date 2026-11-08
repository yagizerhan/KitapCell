using KitapCell.Domain;
using KitapCell.Infrastructure;
using Microsoft.AspNetCore.Http.Features;

namespace KitapCell.Server.Endpoints;

public sealed record BackupList(IReadOnlyList<BackupInfo> Items, bool RestorePending, string DataDirectory);

/// <summary>Yedekleme ve geri yükleme. Bütün veriye dokunduğu için sadece sunucu yöneticisi (server.manage).</summary>
public static class BackupEndpoints
{
    public static void MapBackupEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/backups").WithTags("Yedekleme").RequireAuthorization(Permissions.ServerManage);

        g.MapGet("/", (BackupService backups, DataDirectory dir) =>
            new BackupList(backups.List(), backups.HasPendingRestore, dir.Root));

        g.MapPost("/", async (BackupService backups, CancellationToken ct) => Results.Ok(await backups.CreateAsync("manual", ct)))
            .Audited("backup.create");

        g.MapGet("/{name}", (string name, BackupService backups) =>
        {
            var path = backups.Resolve(name);
            return path is null ? Results.NotFound() : Results.File(path, "application/zip", name, enableRangeProcessing: true);
        })
            .Audited("backup.download");

        g.MapDelete("/{name}", (string name, BackupService backups) =>
            backups.Delete(name) ? Results.NoContent() : Results.NotFound())
            .Audited("backup.delete");

        // Geri yükleme: zip doğrulanır ve bekletilir; sunucu yeniden başlarken uygulanır.
        g.MapPost("/restore", async (HttpRequest request, BackupService backups, CancellationToken ct) =>
        {
            var limit = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = null;
            if (!request.HasFormContentType) return Results.Problem(title: "Yedek dosyası bekleniyordu.", statusCode: 400);
            var form = await request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = long.MaxValue }, ct);
            var file = form.Files.GetFile("file");
            if (file is null) return Results.Problem(title: "Yedek dosyası bekleniyordu.", statusCode: 400);
            try
            {
                await using var stream = file.OpenReadStream();
                await backups.StageRestoreAsync(stream, ct);
                return Results.NoContent();
            }
            catch (InvalidDataException ex)
            {
                return Results.Problem(title: ex.Message, statusCode: 400);
            }
        }).DisableAntiforgery()
            .Audited("backup.restore.stage");

        g.MapDelete("/restore", (BackupService backups) =>
        {
            backups.CancelPendingRestore();
            return Results.NoContent();
        })
            .Audited("backup.restore.cancel");

        // Sunucuyu durdurur. Windows servisi, Docker (restart: unless-stopped) ve masaüstü kabuğu yeniden başlatır.
        api.MapPost("/server/restart", (IHostApplicationLifetime life) =>
        {
            _ = Task.Run(async () => { await Task.Delay(500); life.StopApplication(); });
            return Results.Accepted();
        }).WithTags("Yedekleme").RequireAuthorization(Permissions.ServerManage)
            .Audited("server.restart");
    }
}
