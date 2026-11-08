using System.Security.Claims;
using KitapCell.Application.Circulation;
using KitapCell.Application.Members;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record MemberDetail(
    int Id, int BorrowerId, string DisplayName, string? MemberNo, string? Email, string? ClassName, string Role,
    UserStatus Status, bool MustChangePassword, IReadOnlyList<string> ExtraPermissions, IReadOnlyList<string> Permissions,
    int? MaxActiveLoansOverride, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt, BorrowerSummary Circulation);

public sealed record ImportMembers(IReadOnlyList<NewMember> Members);

public sealed record ImportResult(int Row, string? DisplayName, string? MemberNo, string? ClassName, int? Id,
    string? TemporaryPassword, string? Error);

public static class MemberEndpoints
{
    public static void MapMemberEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/members").WithTags("Üyeler");

        g.MapGet("/", async (string? q, string? filter, int? page, int? pageSize, MemberService members,
            SettingsStore settings, CancellationToken ct) =>
        {
            var f = Enum.TryParse<MemberFilter>(filter, true, out var parsed) ? parsed : MemberFilter.All;
            var size = Math.Clamp(pageSize ?? 50, 1, 200);
            var p = Math.Max(page ?? 1, 1);
            var (items, total) = await members.ListAsync(q, f, p, size, await settings.GetLoanPolicyAsync(ct), ct);
            return Results.Ok(new Paged<MemberRow>(items, total, p, size));
        }).RequireAuthorization(Permissions.MembersRead);

        g.MapGet("/{id:int}", async (int id, KitapCellDbContext db, CirculationService circulation,
            SettingsStore settings, TimeProvider clock) =>
        {
            var borrower = await db.Borrowers.AsNoTracking().Include(b => b.User).FirstOrDefaultAsync(b => b.UserId == id);
            if (borrower?.User is null) return Results.NotFound();
            var u = borrower.User;
            var extra = u.ExtraPermissions.Split(',', StringSplitOptions.RemoveEmptyEntries);
            return Results.Ok(new MemberDetail(u.Id, borrower.Id, u.DisplayName, u.MemberNo, u.Email, u.ClassName, u.Role,
                u.Status, u.MustChangePassword, extra, Roles.EffectivePermissions(u), borrower.MaxActiveLoans,
                u.CreatedAt, u.LastLoginAt,
                await CirculationEndpoints.Summarize(borrower, db, circulation, settings, clock)));
        }).RequireAuthorization(Permissions.MembersRead);

        g.MapPost("/", async (NewMember body, ClaimsPrincipal actor, MemberService members, CancellationToken ct) =>
        {
            try
            {
                var created = await members.CreateAsync(body, actor.IsInRole(Roles.Admin), ct);
                return Results.Created($"/api/v1/members/{created.Id}", created);
            }
            catch (MemberException ex) { return Invalid(ex); }
        }).RequireAuthorization(Permissions.MembersWrite)
            .Audited("member.create", details: a => a.OfType<KitapCell.Application.Members.NewMember>().FirstOrDefault() is { } m ? $"{m.DisplayName} ({m.Role})" : null);

        g.MapPatch("/{id:int}", async (int id, MemberUpdate body, ClaimsPrincipal actor, MemberService members, CancellationToken ct) =>
        {
            try
            {
                await members.UpdateAsync(id, body, actor.IsInRole(Roles.Admin), actor.UserId() ?? 0, ct);
                return Results.NoContent();
            }
            catch (MemberException ex) { return Invalid(ex); }
        }).RequireAuthorization(Permissions.MembersWrite)
            .Audited("member.update", details: a => System.Text.Json.JsonSerializer.Serialize(a.OfType<KitapCell.Application.Members.MemberUpdate>().FirstOrDefault()));

        // Toplu ekleme (CSV'yi tarayıcı ayrıştırır, satırları gönderir). Her satır ayrı denenir;
        // hatalı satır diğerlerini engellemez. Geçici şifreler yalnızca bu cevapta bir kez döner.
        g.MapPost("/import", async (ImportMembers body, ClaimsPrincipal actor, MemberService members, CancellationToken ct) =>
        {
            if (body.Members is null || body.Members.Count == 0) return Results.Problem(title: "Satır yok.", statusCode: 400);
            if (body.Members.Count > 2000) return Results.Problem(title: "Tek seferde en fazla 2000 üye eklenebilir.", statusCode: 400);
            var results = new List<ImportResult>();
            var row = 0;
            foreach (var m in body.Members)
            {
                row++;
                try
                {
                    var created = await members.CreateAsync(m, actor.IsInRole(Roles.Admin), ct);
                    results.Add(new ImportResult(row, m.DisplayName, m.MemberNo, m.ClassName, created.Id, created.TemporaryPassword, null));
                }
                catch (MemberException ex)
                {
                    results.Add(new ImportResult(row, m.DisplayName, m.MemberNo, m.ClassName, null, null, ex.Message));
                }
            }
            return Results.Ok(results);
        }).RequireAuthorization(Permissions.MembersWrite)
            .Audited("member.import", details: a => a.OfType<ImportMembers>().FirstOrDefault()?.Members?.Count.ToString());

        g.MapPost("/{id:int}/reset-password", async (int id, MemberService members, CancellationToken ct) =>
        {
            try { return Results.Ok(new { temporaryPassword = await members.ResetPasswordAsync(id, ct) }); }
            catch (MemberException ex) { return Invalid(ex); }
        }).RequireAuthorization(Permissions.MembersWrite)
            .Audited("member.password.reset");
    }

    private static IResult Invalid(MemberException ex) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [ex.Field] = [ex.Message] }, title: ex.Message);
}
