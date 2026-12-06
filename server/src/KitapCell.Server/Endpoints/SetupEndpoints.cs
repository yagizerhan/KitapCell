using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record SetupStatus(bool IsConfigured, LibraryProfile? Profile, string? LibraryName, string Accent = "blue", bool HasLogo = false);

public sealed record SetupRequest(
    LibraryProfile Profile, string LibraryName, string AdminName, string AdminEmail, string AdminPassword);

public static class SetupEndpoints
{
    public static void MapSetupEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/setup").WithTags("Kurulum");

        g.MapGet("/status", async (KitapCellDbContext db, SettingsStore settings, BrandingStore branding) =>
        {
            var configured = await db.Users.AnyAsync(u => u.Role == Roles.Admin);
            return new SetupStatus(
                configured,
                configured ? await settings.GetAsync(SettingsStore.ProfileKey, LibraryProfile.Institution) : null,
                configured ? await settings.GetAsync<string?>(SettingsStore.NameKey, null) : null,
                configured ? BrandingStore.NormalizeAccent(await settings.GetAsync(SettingsStore.AccentKey, "blue")) : "blue",
                configured && branding.HasLogo);
        });

        // İlk kurulum: varsayılan "admin / 123" yok, yönetici hesabını kullanıcı kendisi oluşturur.
        g.MapPost("/", async (SetupRequest req, KitapCellDbContext db, SettingsStore settings,
            IPasswordHasher<User> hasher, TimeProvider clock) =>
        {
            if (await db.Users.AnyAsync(u => u.Role == Roles.Admin))
                return Results.Problem(title: "Kurulum zaten yapılmış.", statusCode: 409);

            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(req.LibraryName)) errors["libraryName"] = ["Kütüphane adı gerekli."];
            if (string.IsNullOrWhiteSpace(req.AdminName)) errors["adminName"] = ["Ad gerekli."];
            if (!req.AdminEmail.Contains('@')) errors["adminEmail"] = ["Geçerli bir e-posta girin."];
            if (req.AdminPassword.Length < 8) errors["adminPassword"] = ["Şifre en az 8 karakter olmalı."];
            else if (req.AdminPassword.Length > AuthEndpoints.MaxPasswordLength) errors["adminPassword"] = [$"Şifre en fazla {AuthEndpoints.MaxPasswordLength} karakter olabilir."];
            if (errors.Count > 0) return Results.ValidationProblem(errors, title: "Bilgileri kontrol edin.");

            var admin = new User
            {
                DisplayName = req.AdminName.Trim(),
                Email = req.AdminEmail.Trim().ToLowerInvariant(),
                Role = Roles.Admin,
                PasswordHash = "",
                Status = UserStatus.Active,
                CreatedAt = clock.GetUtcNow()
            };
            admin.PasswordHash = hasher.HashPassword(admin, req.AdminPassword);
            db.Users.Add(admin);
            db.Borrowers.Add(new Borrower { User = admin, DisplayName = admin.DisplayName });
            await db.SaveChangesAsync();

            await settings.SetAsync(SettingsStore.ProfileKey, req.Profile);
            await settings.SetAsync(SettingsStore.NameKey, req.LibraryName.Trim());
            return Results.NoContent();
        });
    }
}
