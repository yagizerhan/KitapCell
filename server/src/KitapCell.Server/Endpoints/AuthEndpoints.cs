using System.Security.Claims;
using KitapCell.Application.Members;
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
    public const string Stamp = "stamp";

    /// <summary>
    /// Her istekte oturumun hâlâ geçerli olduğunu kontrol eder: kullanıcı silinmiş, kapatılmış ya da
    /// rolü/şifresi değişmişse (damga farklıysa) oturum düşürülür.
    /// </summary>
    public static async Task ValidateAsync(CookieValidatePrincipalContext ctx)
    {
        var principal = ctx.Principal;
        var id = principal?.UserId();
        var stamp = principal?.FindFirstValue(Stamp);
        var db = ctx.HttpContext.RequestServices.GetRequiredService<KitapCellDbContext>();
        var ok = id is not null && await db.Users.AsNoTracking()
            .AnyAsync(u => u.Id == id && u.Status == UserStatus.Active && u.SecurityStamp == stamp);
        if (!ok)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }

    public static int? UserId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static ClaimsPrincipal Build(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Role, user.Role),
            new(Stamp, user.SecurityStamp)
        };
        claims.AddRange(Roles.EffectivePermissions(user).Select(p => new Claim(Permission, p)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }
}

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record LoginRequest(string Login, string Password, bool Remember = true);

public sealed record MeResponse(
    int Id, string DisplayName, string Role, IReadOnlyList<string> Permissions,
    string? ClassName, bool MustChangePassword, LibraryProfile Profile, string LibraryName, bool SocialEnabled);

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
        }).RequireRateLimiting("login")
            .Audited("auth.login", logFailures: true, details: a => a.OfType<LoginRequest>().FirstOrDefault()?.Login);

        g.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        });

        // Kendi şifresini değiştirme (geçici şifreyle ilk girişte zorunlu).
        api.MapPut("/me/password", async (ChangePasswordRequest req, ClaimsPrincipal principal, KitapCellDbContext db,
            IPasswordService passwords, HttpContext http) =>
        {
            var id = principal.UserId();
            var user = id is null ? null : await db.Users.FindAsync(id.Value);
            if (user is null) return Results.Unauthorized();
            if (!passwords.Verify(user, req.CurrentPassword))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["currentPassword"] = ["Mevcut şifre hatalı."] }, title: "Mevcut şifre hatalı.");
            if (req.NewPassword.Length < 8)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = ["Yeni şifre en az 8 karakter olmalı."] }, title: "Yeni şifre en az 8 karakter olmalı.");
            user.PasswordHash = passwords.Hash(user, req.NewPassword);
            user.MustChangePassword = false;
            user.RotateSecurityStamp(); // diğer cihazlardaki oturumlar düşer
            await db.SaveChangesAsync();
            // Bu cihazda yeni damgayla oturumu yenile.
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthClaims.Build(user),
                new AuthenticationProperties { IsPersistent = true });
            return Results.NoContent();
        }).RequireAuthorization().WithTags("Kimlik")
            .Audited("auth.password.change");

        g.MapGet("/me", async (ClaimsPrincipal principal, KitapCellDbContext db, SettingsStore settings) =>
        {
            var id = principal.UserId();
            var user = id is null ? null : await db.Users.FindAsync(id.Value);
            if (user is null) return Results.Unauthorized();
            var profile = await settings.GetAsync(SettingsStore.ProfileKey, LibraryProfile.Institution);
            var name = await settings.GetAsync(SettingsStore.NameKey, "KitapCell");
            return Results.Ok(new MeResponse(user.Id, user.DisplayName, user.Role, Roles.EffectivePermissions(user),
                user.ClassName, user.MustChangePassword, profile, name, await settings.GetAsync(SocialEndpoints.SocialEnabledKey, true)));
        }).RequireAuthorization();
    }
}
