namespace KitapCell.Domain;

public enum UserStatus { Active = 0, Pending = 1, Disabled = 2 }

public class User
{
    public int Id { get; set; }
    public required string DisplayName { get; set; }
    public string? Email { get; set; }
    /// <summary>Okul no / üye no. Girişte e-posta yerine kullanılabilir.</summary>
    public string? MemberNo { get; set; }
    public required string PasswordHash { get; set; }
    public required string Role { get; set; }
    public UserStatus Status { get; set; }
    public string? ClassName { get; set; }
    public string? AvatarPath { get; set; }
    public bool MustChangePassword { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    /// <summary>Rolün üstüne eklenen kişiye özel izinler (virgülle ayrılmış izin adları).</summary>
    public string ExtraPermissions { get; set; } = "";
    /// <summary>
    /// Rol, izin, durum veya şifre değişince yenilenir; eski damgalı oturumlar geçersiz olur.
    /// </summary>
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Okuma etkinliği (başladı, bitirdi, puan, yorum) başkalarının akışında görünsün mü; profil açık mı.</summary>
    public bool ShareActivity { get; set; } = true;
    /// <summary>Kapatılan bildirim türleri, virgülle (NotificationType adları).</summary>
    public string MutedNotifications { get; set; } = "";
    /// <summary>KOReader eşitleme şifresinin (KOReader'ın gönderdiği MD5'in) SHA-256'sı; boşsa eşitleme kapalı.</summary>
    public string? KosyncKeyHash { get; set; }

    public void RotateSecurityStamp() => SecurityStamp = Guid.NewGuid().ToString("N");
}

/// <summary>Sabit izin adları. Uç noktalar bu adlarla korunur.</summary>
public static class Permissions
{
    public const string CatalogRead = "catalog.read";
    public const string CatalogWrite = "catalog.write";
    public const string CatalogDelete = "catalog.delete";
    public const string CirculationDesk = "circulation.desk";
    public const string MembersRead = "members.read";
    public const string MembersWrite = "members.write";
    public const string ReportsRead = "reports.read";
    public const string SettingsWrite = "settings.write";
    public const string ServerManage = "server.manage";

    public static readonly string[] All =
    [
        CatalogRead, CatalogWrite, CatalogDelete, CirculationDesk, MembersRead,
        MembersWrite, ReportsRead, SettingsWrite, ServerManage
    ];
}

/// <summary>Varsayılan roller ve izinleri.</summary>
public static class Roles
{
    public const string Admin = "admin";
    public const string Librarian = "librarian";
    public const string Volunteer = "volunteer";
    public const string Member = "member";

    public static IReadOnlyList<string> PermissionsFor(string role) => role switch
    {
        Admin => Permissions.All,
        Librarian =>
        [
            Permissions.CatalogRead, Permissions.CatalogWrite, Permissions.CatalogDelete,
            Permissions.CirculationDesk, Permissions.MembersRead, Permissions.MembersWrite,
            Permissions.ReportsRead
        ],
        Volunteer => [Permissions.CatalogRead, Permissions.CirculationDesk, Permissions.MembersRead],
        _ => [Permissions.CatalogRead]
    };

    public static IReadOnlyList<string> EffectivePermissions(User user)
    {
        var extra = user.ExtraPermissions
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return PermissionsFor(user.Role).Concat(extra).Distinct().ToList();
    }
}
