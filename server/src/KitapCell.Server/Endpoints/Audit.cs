using System.Security.Claims;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record AuditRow(long Id, DateTimeOffset At, int? UserId, string? UserName, string Action, string? Target, string? Details, string? Ip);

/// <summary>
/// Denetim günlüğü: uç noktaya <c>.Audited("works.delete")</c> eklenince başarılı (2xx) her çağrı
/// kim/ne zaman/hangi kayıt olarak yazılır. Şifre gibi gövde alanları yazılmaz; sadece rota değerleri
/// ve verilirse <c>details</c> seçicisinin döndürdüğü kısa metin.
/// </summary>
public static class Audit
{
    public static TBuilder Audited<TBuilder>(this TBuilder builder, string action, bool logFailures = false,
        Func<IList<object?>, string?>? details = null) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var result = await next(ctx);
            var status = result is IStatusCodeHttpResult s ? s.StatusCode ?? 200 : ctx.HttpContext.Response.StatusCode;
            var ok = status < 400;
            if (!ok && !logFailures) return result;

            var http = ctx.HttpContext;
            var route = string.Join(",", http.Request.RouteValues
                .Where(kv => kv.Key is not ("action" or "controller"))
                .Select(kv => $"{kv.Key}={kv.Value}"));
            string? extra = null;
            try { extra = details?.Invoke(ctx.Arguments); } catch { /* ayrıntı alınamazsa sadece eylem yazılır */ }

            var db = http.RequestServices.GetRequiredService<KitapCellDbContext>();
            db.AuditLogs.Add(new AuditLog
            {
                At = http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow(),
                UserId = http.User.UserId(),
                UserName = http.User.FindFirstValue(ClaimTypes.Name),
                Action = ok ? action : action + ".failed",
                Target = string.IsNullOrEmpty(route) ? null : Trim(route, 200),
                Details = extra is null ? null : Trim(extra, 4000),
                Ip = http.Connection.RemoteIpAddress?.ToString()
            });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { /* günlük yazılamadı diye işlem bozulmasın */ }
            return result;
        });

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];

    public static void MapAuditEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/audit", async (int? page, string? action, KitapCellDbContext db) =>
        {
            var size = 100;
            var p = Math.Max(1, page ?? 1);
            var q = db.AuditLogs.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action.StartsWith(action));
            var total = await q.CountAsync();
            var items = await q.OrderByDescending(a => a.Id).Skip((p - 1) * size).Take(size)
                .Select(a => new AuditRow(a.Id, a.At, a.UserId, a.UserName, a.Action, a.Target, a.Details, a.Ip))
                .ToListAsync();
            return Results.Ok(new Paged<AuditRow>(items, total, p, size));
        }).WithTags("Yedekleme").RequireAuthorization(Permissions.ServerManage);
    }
}
