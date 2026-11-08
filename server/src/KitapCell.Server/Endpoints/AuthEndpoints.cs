using System.Security.Claims;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public static class AuthClaims
{
    public const string Permission = "perm";

    public static int? UserId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static ClaimsPrincipal Build(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Role, user.Role)
        };
        claims.AddRange(Roles.EffectivePermissions(user).Select(p => new Claim(Permission, p)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }
}

public sealed record LoginRequest(string Login, string Password, bool Remember = true);

public sealed record MeResponse(
    int Id, string DisplayName, string Role, IReadOnlyList<string> Permissions,
    string? ClassName, bool MustChangePassword, LibraryProfile Profile, string LibraryName);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth").WithTags("Kimlik");

        g.MapPost("/login", async (LoginRequest req, KitapCellDbContext db, IPasswordHasher<User> hasher,
            TimeProvider clock, HttpContext http) =>
        {
            var login = req.Login.Trim();
            var user = await db.Users.FirstOrDefaultAsync(u =>
                u.Email == login.ToLower() || u.MemberNo == login);

            // Kullanıcı yoksa da aynı hatayı ver: hangi hesapların var olduğu sızmasın.
            if (user is null || user.Status != UserStatus.Active ||
                hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password) == PasswordVerificationResult.Failed)
                return Results.Problem(title: "Giriş bilgileri hatalı.", statusCode: 401);

            user.LastLoginAt = clock.GetUtcNow();
            await db.SaveChangesAsync();

            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthClaims.Build(user),
                new AuthenticationProperties { IsPersistent = req.Remember });
            return Results.NoContent();
        }).RequireRateLimiting("login");

        g.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        });

        g.MapGet("/me", async (ClaimsPrincipal principal, KitapCellDbContext db, SettingsStore settings) =>
        {
            var id = principal.UserId();
            var user = id is null ? null : await db.Users.FindAsync(id.Value);
            if (user is null) return Results.Unauthorized();
            var profile = await settings.GetAsync(SettingsStore.ProfileKey, LibraryProfile.Institution);
            var name = await settings.GetAsync(SettingsStore.NameKey, "KitapCell");
            return Results.Ok(new MeResponse(user.Id, user.DisplayName, user.Role, Roles.EffectivePermissions(user),
                user.ClassName, user.MustChangePassword, profile, name));
        }).RequireAuthorization();
    }
}
