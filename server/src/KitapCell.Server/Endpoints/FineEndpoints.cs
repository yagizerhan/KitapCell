using System.Security.Claims;
using KitapCell.Domain;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record FineDto(int Id, decimal Amount, string Reason, string Title, DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt, DateTimeOffset? WaivedAt);

/// <summary>Gecikme cezaları: listele, ödendi işaretle, affet. Hepsi denetim günlüğüne yazılır.</summary>
public static class FineEndpoints
{
    public static void MapFineEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("").WithTags("Dolaşım").RequireAuthorization(Permissions.CirculationDesk);

        g.MapGet("/borrowers/{id:int}/fines", async (int id, KitapCellDbContext db) =>
            Results.Ok(await db.Fines.AsNoTracking().Where(f => f.Loan!.BorrowerId == id)
                .OrderBy(f => f.PaidAt != null || f.WaivedAt != null).ThenByDescending(f => f.CreatedAt).Take(100)
                .Select(f => new FineDto(f.Id, f.Amount, f.Reason, f.Loan!.Copy!.Edition!.Work!.Title, f.CreatedAt, f.PaidAt, f.WaivedAt))
                .ToListAsync()));

        g.MapPost("/fines/{id:int}/pay", async (int id, KitapCellDbContext db, TimeProvider clock) =>
        {
            var fine = await db.Fines.FirstOrDefaultAsync(f => f.Id == id);
            if (fine is null) return Results.NotFound();
            if (!fine.IsOutstanding) return Results.Problem(title: "Bu ceza zaten kapatılmış.", statusCode: 409);
            fine.PaidAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).Audited("fine.pay");

        g.MapPost("/fines/{id:int}/waive", async (int id, ClaimsPrincipal user, KitapCellDbContext db, TimeProvider clock) =>
        {
            var fine = await db.Fines.FirstOrDefaultAsync(f => f.Id == id);
            if (fine is null) return Results.NotFound();
            if (!fine.IsOutstanding) return Results.Problem(title: "Bu ceza zaten kapatılmış.", statusCode: 409);
            fine.WaivedAt = clock.GetUtcNow();
            fine.WaivedByUserId = user.UserId();
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).Audited("fine.waive");
    }
}
