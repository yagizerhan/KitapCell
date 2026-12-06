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
    public const string MustChangePassword = "must_change_password";

    /// <summary>
    /// Her istekte oturumun hâlâ geçerli olduğunu kontrol eder: kullanıcı silinmiş, kapatılmış ya da
    /// rolü/şifresi değişmişse (damga farklıysa) oturum düşürülür. Kısa süreli bellek önbelleğiyle
    /// SQLite okuma yükü azaltılır; değişiklik anında önbellek temizlenir.
    /// </summary>
    public static async Task ValidateAsync(CookieValidatePrincipalContext ctx)
    {
        var principal = ctx.Principal;
        var id = principal?.UserId();
        var stamp = principal?.FindFirstValue(Stamp);
        var ok = false;
        if (id is { } uid && !string.IsNullOrEmpty(stamp))
        {
            var db = ctx.HttpContext.RequestServices.GetRequiredService<KitapCellDbContext>();
            var cache = ctx.HttpContext.RequestServices.GetRequiredService<IUserStampCache>();
            ok = await cache.IsValidAsync(uid, stamp, async ct =>
            {
                var row = await db.Users.AsNoTracking()
                    .Where(u => u.Id == uid)
                    .Select(u => new { u.Status, u.SecurityStamp })
                    .FirstOrDefaultAsync(ct);
                return row is null ? (false, null) : (row.Status == UserStatus.Active, row.SecurityStamp);
            }, ctx.HttpContext.RequestAborted);
        }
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
        if (user.MustChangePassword)
            claims.Add(new(MustChangePassword, "1"));
        claims.AddRange(Roles.EffectivePermissions(user).Select(p => new Claim(Permission, p)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }
}

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record LoginRequest(string Login, string Password, bool Remember = true);

public sealed record MeResponse(
    int Id, string DisplayName, string Role, IReadOnlyList<string> Permissions,
    string? ClassName, bool MustChangePassword, LibraryProfile Profile, string LibraryName, bool SocialEnabled,
    string Accent = "blue", bool HasLogo = false);

public static class AuthEndpoints
{
    public const int MaxPasswordLength = 128;

    public static void MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth").WithTags("Kimlik");

        g.MapPost("/login", async (LoginRequest req, KitapCellDbContext db, IPasswordHasher<User> hasher,
            TimeProvider clock, HttpContext http) =>
        {
            if (req.Password.Length > MaxPasswordLength)
                return Results.Problem(title: "Giriş bilgileri hatalı.", statusCode: 401);

            var login = req.Login.Trim();
            var loginLower = login.ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u =>
                u.Email == loginLower || u.MemberNo == login);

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
            IPasswordService passwords, IUserStampCache stampCache, HttpContext http) =>
        {
            var id = principal.UserId();
            var user = id is null ? null : await db.Users.FindAsync(id.Value);
            if (user is null) return Results.Unauthorized();
            if (req.CurrentPassword.Length > MaxPasswordLength || !passwords.Verify(user, req.CurrentPassword))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["currentPassword"] = ["Mevcut şifre hatalı."] }, title: "Mevcut şifre hatalı.");
            if (req.NewPassword.Length < 8)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = ["Yeni şifre en az 8 karakter olmalı."] }, title: "Yeni şifre en az 8 karakter olmalı.");
            if (req.NewPassword.Length > MaxPasswordLength)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = [$"Yeni şifre en fazla {MaxPasswordLength} karakter olabilir."] }, title: $"Yeni şifre en fazla {MaxPasswordLength} karakter olabilir.");
            user.PasswordHash = passwords.Hash(user, req.NewPassword);
            user.MustChangePassword = false;
            user.RotateSecurityStamp(); // diğer cihazlardaki oturumlar düşer
            await db.SaveChangesAsync();
            stampCache.Invalidate(user.Id);
            // Bu cihazda yeni damgayla oturumu yenile.
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthClaims.Build(user),
                new AuthenticationProperties { IsPersistent = true });
            return Results.NoContent();
        }).RequireAuthorization().WithTags("Kimlik")
            .Audited("auth.password.change");

        g.MapGet("/me", async (ClaimsPrincipal principal, KitapCellDbContext db, SettingsStore settings, BrandingStore branding) =>
        {
            var id = principal.UserId();
            var user = id is null ? null : await db.Users.FindAsync(id.Value);
            if (user is null) return Results.Unauthorized();
            var profile = await settings.GetAsync(SettingsStore.ProfileKey, LibraryProfile.Institution);
            var name = await settings.GetAsync(SettingsStore.NameKey, "KitapCell");
            var accent = BrandingStore.NormalizeAccent(await settings.GetAsync(SettingsStore.AccentKey, "blue"));
            return Results.Ok(new MeResponse(user.Id, user.DisplayName, user.Role, Roles.EffectivePermissions(user),
                user.ClassName, user.MustChangePassword, profile, name,
                await settings.GetAsync(SocialEndpoints.SocialEnabledKey, true), accent, branding.HasLogo));
        }).RequireAuthorization();
    }
}
