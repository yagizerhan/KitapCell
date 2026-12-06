using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using KitapCell.Application.Reading;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record KosyncPut(string? Document, string? Progress, double? Percentage, string? Device, string? Device_id);

/// <summary>
/// KOReader "İlerleme eşitleme" (kosync) sunucusu. KOReader'da sunucu adresi olarak <c>http://sunucu:port/kosync</c> verilir;
/// kullanıcı adı e-posta ya da üye no, şifre KitapCell'de "KOReader eşitleme" kartından alınan ayrı şifre.
/// KOReader şifrenin MD5'ini gönderir; sunucu onun SHA-256'sını saklar (asıl hesap şifresi KOReader'a hiç girilmez).
/// Belge kimliği KOReader'ın kısmi MD5'idir ("ikili" yöntem); dosya bu kimlikle bulunur, konum KitapCell okuyucusuna da yansır.
/// </summary>
public static class KosyncEndpoints
{
    public static void MapKosyncEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/kosync").WithTags("KOReader");

        // Hesaplar KitapCell'de açılır; KOReader'dan kayıt kapalı.
        g.MapPost("/users/create", () => Results.Json(new { code = 2005, message = "Hesap KitapCell'den açılır; KitapCell'deki KOReader şifresiyle giriş yapın." }, statusCode: 402));

        g.MapGet("/users/auth", async (HttpContext http, KitapCellDbContext db) =>
            await AuthAsync(http, db) is null ? Unauthorized() : Results.Ok(new { authorized = "OK" }))
            .RequireRateLimiting("kosync-auth");

        g.MapPut("/syncs/progress", async (KosyncPut body, HttpContext http, KitapCellDbContext db, FileStore files,
            ShelfService shelf, TimeProvider clock) =>
        {
            var user = await AuthAsync(http, db);
            if (user is null) return Unauthorized();
            if (string.IsNullOrWhiteSpace(body.Document) || body.Document.Length > 64 || body.Progress is null || body.Progress.Length > 2000
                || body.Percentage is not (>= 0 and <= 1))
                return Results.Json(new { code = 2003, message = "Geçersiz istek" }, statusCode: 400);
            var now = clock.GetUtcNow();
            var doc = body.Document.ToLowerInvariant();
            var row = await db.KosyncProgress.FirstOrDefaultAsync(k => k.UserId == user.Id && k.Document == doc);
            if (row is null) db.KosyncProgress.Add(row = new KosyncProgress { UserId = user.Id, Document = doc, Progress = body.Progress });
            row.Progress = body.Progress;
            row.Percentage = body.Percentage.Value;
            row.Device = Trim(body.Device);
            row.DeviceId = Trim(body.Device_id);
            row.UpdatedAt = now;
            await db.SaveChangesAsync();

            // KitapCell okuyucusuna yansıt: PDF'te sayfa numarası aynen, EPUB'da yüzde ("fraction:0.42").
            var file = await FindFileAsync(db, files, doc);
            if (file is not null)
            {
                var locator = file.Format == FileFormat.Pdf && int.TryParse(body.Progress, out var page) ? page.ToString()
                    : $"fraction:{body.Percentage.Value.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture)}";
                var p = await db.ReadingProgress.FirstOrDefaultAsync(x => x.UserId == user.Id && x.DigitalFileId == file.Id);
                var isNew = p is null;
                if (p is null) db.ReadingProgress.Add(p = new ReadingProgress { UserId = user.Id, DigitalFileId = file.Id, Locator = locator, StartedAt = now });
                var justFinished = body.Percentage >= 0.995 && p.FinishedAt is null;
                p.Locator = locator;
                p.Percent = body.Percentage.Value;
                p.UpdatedAt = now;
                p.DeviceLabel = row.Device is null ? "KOReader" : $"KOReader · {row.Device}";
                p.FinishedAt = body.Percentage >= 0.995 ? p.FinishedAt ?? now : null;
                await db.SaveChangesAsync();
                if (isNew || justFinished)
                {
                    var workId = await db.Editions.Where(e => e.Id == file.EditionId).Select(e => e.WorkId).FirstAsync();
                    await shelf.TouchFromReadingAsync(user.Id, workId, justFinished);
                }
            }
            return Results.Ok(new { document = doc, timestamp = now.ToUnixTimeSeconds() });
        }).RequireRateLimiting("kosync");

        g.MapGet("/syncs/progress/{document}", async (string document, HttpContext http, KitapCellDbContext db, FileStore files) =>
        {
            var user = await AuthAsync(http, db);
            if (user is null) return Unauthorized();
            var doc = document.ToLowerInvariant();
            var row = await db.KosyncProgress.AsNoTracking().FirstOrDefaultAsync(k => k.UserId == user.Id && k.Document == doc);
            // PDF'te KitapCell'de daha yeni okunmuşsa o sayfa verilir (EPUB konumu KOReader biçimine çevrilemiyor).
            var file = await FindFileAsync(db, files, doc);
            if (file?.Format == FileFormat.Pdf)
            {
                var web = await db.ReadingProgress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.Id && x.DigitalFileId == file.Id);
                if (web is not null && int.TryParse(web.Locator, out _) && (row is null || web.UpdatedAt > row.UpdatedAt.AddSeconds(5)))
                    return Results.Ok(new { document = doc, progress = web.Locator, percentage = web.Percent, device = web.DeviceLabel ?? "KitapCell",
                        device_id = "kitapcell", timestamp = web.UpdatedAt.ToUnixTimeSeconds() });
            }
            if (row is null) return Results.Ok(new { });
            return Results.Ok(new { document = doc, progress = row.Progress, percentage = row.Percentage, device = row.Device,
                device_id = row.DeviceId, timestamp = row.UpdatedAt.ToUnixTimeSeconds() });
        }).RequireRateLimiting("kosync");

        // ── KitapCell tarafı: eşitleme şifresi ──────────────────────────────
        var me = app.MapGroup("/api/v1/me/kosync").WithTags("KOReader").RequireAuthorization();

        me.MapGet("/", async (ClaimsPrincipal principal, KitapCellDbContext db) =>
        {
            var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == principal.UserId());
            return Results.Ok(new { enabled = u.KosyncKeyHash is not null, username = u.Email ?? u.MemberNo });
        });

        me.MapPost("/", async (ClaimsPrincipal principal, KitapCellDbContext db) =>
        {
            var u = await db.Users.FirstAsync(x => x.Id == principal.UserId());
            var username = u.Email ?? u.MemberNo;
            if (username is null) return Results.Problem(title: "Hesabında e-posta ya da üye numarası olmalı.", statusCode: 400);
            const string alphabet = "abcdefghjkmnpqrstuvwxyz23456789";
            var password = new string(Enumerable.Range(0, 16).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray());
            u.KosyncKeyHash = Hash(Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(password))));
            await db.SaveChangesAsync();
            return Results.Ok(new { username, password });
        }).Audited("kosync.enable");

        me.MapDelete("/", async (ClaimsPrincipal principal, KitapCellDbContext db) =>
        {
            var u = await db.Users.FirstAsync(x => x.Id == principal.UserId());
            u.KosyncKeyHash = null;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    private static IResult Unauthorized() => Results.Json(new { code = 2001, message = "Unauthorized" }, statusCode: 401);

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Length > 100 ? s[..100] : s;

    private static string Hash(string md5Hex) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(md5Hex.ToLowerInvariant())));

    private static async Task<User?> AuthAsync(HttpContext http, KitapCellDbContext db)
    {
        var login = http.Request.Headers["x-auth-user"].ToString().Trim();
        var key = http.Request.Headers["x-auth-key"].ToString().Trim();
        if (login.Length == 0 || key.Length != 32) return null;
        var loginLower = login.ToLowerInvariant();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == loginLower || u.MemberNo == login);
        if (user is null || user.Status != UserStatus.Active || user.KosyncKeyHash is null) return null;
        var ok = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(key)), Encoding.ASCII.GetBytes(user.KosyncKeyHash));
        return ok ? user : null;
    }

    /// <summary>Kısmi MD5 ile dosyayı bulur; eski dosyaların kimliği ilk ihtiyaçta hesaplanıp saklanır.</summary>
    private static async Task<DigitalFile?> FindFileAsync(KitapCellDbContext db, FileStore files, string doc)
    {
        var file = await db.DigitalFiles.FirstOrDefaultAsync(f => f.PartialMd5 == doc);
        if (file is not null) return file;
        var missing = await db.DigitalFiles.Where(f => f.PartialMd5 == null).Take(500).ToListAsync();
        if (missing.Count == 0) return null;
        foreach (var f in missing)
        {
            var full = files.Resolve(f.RelativePath);
            f.PartialMd5 = full is not null && File.Exists(full) ? FileStore.PartialMd5(full) : "";
        }
        await db.SaveChangesAsync();
        return missing.FirstOrDefault(f => f.PartialMd5 == doc);
    }
}
