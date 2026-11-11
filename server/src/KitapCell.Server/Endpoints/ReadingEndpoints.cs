using System.Security.Claims;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record ProgressDto(string Locator, double Percent, DateTimeOffset UpdatedAt, string? DeviceLabel);

public sealed record ProgressUpdate(string Locator, double Percent, string? DeviceLabel);

public sealed record ReadingItem(int FileId, FileFormat Format, int WorkId, string Title, IReadOnlyList<string> Authors,
    int EditionId, bool HasCover, double Percent, DateTimeOffset UpdatedAt);

public sealed record FileInfoDto(int Id, FileFormat Format, long SizeBytes, int WorkId, string Title, IReadOnlyList<string> Authors);

public static class ReadingEndpoints
{
    public static void MapReadingEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("").WithTags("Okuma");

        // Büyük dosya: istek gövdesi sınırı bu uç için 200 MB'a çıkarılır ve form elle okunur.
        g.MapPost("/editions/{id:int}/files", async (int id, HttpRequest request, KitapCellDbContext db, FileStore files,
            TimeProvider clock, CancellationToken ct) =>
        {
            var edition = await db.Editions.FirstOrDefaultAsync(e => e.Id == id, ct);
            if (edition is null) return Results.NotFound();
            var limit = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = FileStore.MaxBytes + 1024 * 1024;
            if (!request.HasFormContentType) return Results.Problem(title: "Dosya bekleniyordu.", statusCode: 400);

            var form = await request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = FileStore.MaxBytes }, ct);
            var file = form.Files.GetFile("file");
            if (file is null) return Results.Problem(title: "Dosya bekleniyordu.", statusCode: 400);

            try
            {
                await using var stream = file.OpenReadStream();
                var stored = await files.SaveAsync(stream, ct);
                var existing = await db.DigitalFiles.FirstOrDefaultAsync(f => f.EditionId == id && f.Sha256 == stored.Sha256, ct);
                if (existing is not null) return Results.Ok(new { existing.Id, existing.Format, existing.SizeBytes });

                var full = files.Resolve(stored.RelativePath);
                var row = new DigitalFile
                {
                    EditionId = id, Format = stored.Format, RelativePath = stored.RelativePath,
                    SizeBytes = stored.SizeBytes, Sha256 = stored.Sha256, AddedAt = clock.GetUtcNow(),
                    PartialMd5 = full is null ? null : FileStore.PartialMd5(full)
                };
                db.DigitalFiles.Add(row);
                await db.SaveChangesAsync(ct);
                return Results.Created($"/api/v1/files/{row.Id}", new { row.Id, row.Format, row.SizeBytes });
            }
            catch (InvalidDataException ex)
            {
                return Results.Problem(title: ex.Message, statusCode: 400);
            }
        }).RequireAuthorization(Permissions.CatalogWrite).DisableAntiforgery()
            .Audited("catalog.file.upload");

        // E-kitap dosyalarından kitap: bilgiler dosyanın içinden okunur; katalogda varsa ona eklenir, yoksa yeni kitap açılır.
        g.MapPost("/files/import", async (HttpRequest request, KitapCell.Infrastructure.Ebooks.EbookImportService importer, CancellationToken ct) =>
        {
            var limit = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = 20 * (FileStore.MaxBytes + 1024 * 1024);
            if (!request.HasFormContentType) return Results.Problem(title: "Dosya bekleniyordu.", statusCode: 400);
            var form = await request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = 20 * FileStore.MaxBytes }, ct);
            if (form.Files.Count is 0 or > 20) return Results.Problem(title: "Bir seferde 1–20 dosya yüklenebilir.", statusCode: 400);
            var results = new List<KitapCell.Infrastructure.Ebooks.EbookImportResult>();
            foreach (var file in form.Files)
            {
                await using var stream = file.OpenReadStream();
                results.Add(await importer.ImportAsync(stream, Path.GetFileName(file.FileName), ct));
            }
            return Results.Ok(results);
        }).RequireAuthorization(Permissions.CatalogWrite).DisableAntiforgery()
            .Audited("catalog.file.import");

        g.MapGet("/files/import/folder", (DataDirectory dir) => Results.Ok(new { folder = dir.Import }))
            .RequireAuthorization(Permissions.SettingsWrite);

        g.MapDelete("/files/{id:int}", async (int id, KitapCellDbContext db, FileStore files, CancellationToken ct) =>
        {
            var row = await db.DigitalFiles.FirstOrDefaultAsync(f => f.Id == id, ct);
            if (row is null) return Results.NotFound();
            db.ReadingProgress.RemoveRange(db.ReadingProgress.Where(p => p.DigitalFileId == id));
            db.DigitalFiles.Remove(row);
            await db.SaveChangesAsync(ct);
            // Aynı içerik başka baskıda kullanılmıyorsa diskten de sil.
            if (!await db.DigitalFiles.AnyAsync(f => f.Sha256 == row.Sha256, ct)) files.DeleteIfExists(row.RelativePath);
            return Results.NoContent();
        }).RequireAuthorization(Permissions.CatalogDelete)
            .Audited("catalog.file.delete");

        g.MapGet("/files/{id:int}", async (int id, ClaimsPrincipal user, KitapCellDbContext db, SettingsStore settings) =>
        {
            if (!await CanRead(user, settings)) return Results.Unauthorized();
            var f = await db.DigitalFiles.AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new FileInfoDto(x.Id, x.Format, x.SizeBytes, x.Edition!.WorkId, x.Edition.Work!.Title,
                    Work.SplitAuthors(x.Edition.Work.AuthorNames)))
                .FirstOrDefaultAsync();
            return f is null ? Results.NotFound() : Results.Ok(f);
        });

        // Range destekli: PDF.js büyük dosyaları parça parça ister.
        g.MapGet("/files/{id:int}/content", async (int id, ClaimsPrincipal user, KitapCellDbContext db,
            SettingsStore settings, FileStore files) =>
        {
            if (!await CanRead(user, settings)) return Results.Unauthorized();
            var row = await db.DigitalFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);
            var full = row is null ? null : files.Resolve(row.RelativePath);
            if (row is null || full is null) return Results.NotFound();
            var type = FileFormats.MimeType(row.Format);
            return Results.File(full, type, enableRangeProcessing: true,
                entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{row.Sha256[..16]}\""));
        });

        g.MapGet("/files/{id:int}/progress", async (int id, ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var userId = user.UserId()!.Value;
            var p = await db.ReadingProgress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId && x.DigitalFileId == id);
            return p is null ? Results.NoContent() : Results.Ok(new ProgressDto(p.Locator, p.Percent, p.UpdatedAt, p.DeviceLabel));
        }).RequireAuthorization();

        g.MapPut("/files/{id:int}/progress", async (int id, ProgressUpdate body, ClaimsPrincipal user, KitapCellDbContext db,
            TimeProvider clock, KitapCell.Application.Reading.ShelfService shelf) =>
        {
            if (string.IsNullOrWhiteSpace(body.Locator) || body.Locator.Length > 2000 || body.Percent is < 0 or > 1)
                return Results.Problem(title: "Geçersiz konum.", statusCode: 400);
            var workId = await db.DigitalFiles.Where(f => f.Id == id).Select(f => (int?)f.Edition!.WorkId).FirstOrDefaultAsync();
            if (workId is null) return Results.NotFound();

            var userId = user.UserId()!.Value;
            var now = clock.GetUtcNow();
            var p = await db.ReadingProgress.FirstOrDefaultAsync(x => x.UserId == userId && x.DigitalFileId == id);
            if (p is null)
            {
                p = new ReadingProgress { UserId = userId, DigitalFileId = id, Locator = body.Locator, StartedAt = now };
                db.ReadingProgress.Add(p);
            }
            // Okuma süresi: art arda gelen kayıtlar arasındaki süre (en çok 3 dk; uzun ara = okumuyor).
            var gap = (now - p.UpdatedAt).TotalSeconds;
            if (p.UpdatedAt != default && gap is > 0 and <= 180)
            {
                var local = TimeZoneInfo.ConvertTime(now, clock.LocalTimeZone);
                var day = local.Year * 10000 + local.Month * 100 + local.Day;
                var rd = await db.ReadingDays.FirstOrDefaultAsync(d => d.UserId == userId && d.Day == day);
                if (rd is null) db.ReadingDays.Add(rd = new ReadingDay { UserId = userId, Day = day });
                rd.Seconds += (long)gap;
            }
            p.Locator = body.Locator;
            p.Percent = body.Percent;
            p.UpdatedAt = now;
            p.DeviceLabel = body.DeviceLabel?.Length > 100 ? body.DeviceLabel[..100] : body.DeviceLabel;
            var wasNew = p.UpdatedAt == default || p.StartedAt == now;
            var justFinished = body.Percent >= 0.995 && p.FinishedAt is null;
            p.FinishedAt = body.Percent >= 0.995 ? p.FinishedAt ?? now : null;
            await db.SaveChangesAsync();
            if (wasNew || justFinished) await shelf.TouchFromReadingAsync(userId, workId.Value, justFinished);
            return Results.NoContent();
        }).RequireAuthorization();

        // "Okumaya devam et": son okunan, bitirilmemiş dosyalar.
        g.MapGet("/me/reading", async (ClaimsPrincipal user, KitapCellDbContext db) =>
        {
            var userId = user.UserId()!.Value;
            var items = await db.ReadingProgress.AsNoTracking()
                .Where(p => p.UserId == userId && p.FinishedAt == null)
                .OrderByDescending(p => p.UpdatedAt)
                .Take(12)
                .Select(p => new ReadingItem(p.DigitalFileId, p.DigitalFile!.Format, p.DigitalFile.Edition!.WorkId,
                    p.DigitalFile.Edition.Work!.Title,
                    Work.SplitAuthors(p.DigitalFile.Edition.Work.AuthorNames),
                    p.DigitalFile.EditionId, p.DigitalFile.Edition.CoverPath != null, p.Percent, p.UpdatedAt))
                .ToListAsync();
            return Results.Ok(items);
        }).RequireAuthorization();
    }

    private static async Task<bool> CanRead(ClaimsPrincipal user, SettingsStore settings) =>
        user.HasClaim(AuthClaims.Permission, Permissions.CatalogRead)
        || await settings.GetAsync(CatalogEndpoints.GuestAccessKey, GuestAccess.None) >= GuestAccess.Read;
}
