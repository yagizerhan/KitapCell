using System.Security.Cryptography;
using KitapCell.Application.Circulation;
using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Application.Members;

public interface IPasswordService
{
    string Hash(User user, string password);
    bool Verify(User user, string password);
}

public enum MemberFilter { All, Overdue, Pending, Disabled }

public sealed record MemberRow(
    int Id, int BorrowerId, string DisplayName, string? MemberNo, string? Email, string? ClassName,
    string Role, UserStatus Status, int ActiveLoans, int OverdueLoans, int Reputation);

public sealed record NewMember(string DisplayName, string? MemberNo, string? Email, string? ClassName, string Role);

public sealed record MemberUpdate(
    string? DisplayName, string? ClassName, string? Role, UserStatus? Status,
    IReadOnlyList<string>? ExtraPermissions, int? MaxActiveLoans, bool ClearMaxActiveLoans = false);

public sealed record CreatedMember(int Id, int BorrowerId, string TemporaryPassword);

public sealed class MemberException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

public sealed class MemberService(IAppDbContext db, IPasswordService passwords, TimeProvider clock, IUserStampCache? stampCache = null)
{
    private static readonly HashSet<string> KnownRoles = [Roles.Admin, Roles.Librarian, Roles.Volunteer, Roles.Member];

    public async Task<(IReadOnlyList<MemberRow> Items, int Total)> ListAsync(
        string? q, MemberFilter filter, int page, int pageSize, LoanPolicy policy, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var query = db.Borrowers.AsNoTracking().Where(b => b.User != null);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            var lower = term.ToLowerInvariant();
            query = query.Where(b => EF.Functions.Like(b.DisplayName, $"%{term}%")
                                     || b.User!.MemberNo == term
                                     || b.User!.Email == lower);
        }

        query = filter switch
        {
            MemberFilter.Overdue => query.Where(b => b.Loans.Any(l => l.ReturnedAt == null && l.DueAt < now)),
            MemberFilter.Pending => query.Where(b => b.User!.Status == UserStatus.Pending),
            MemberFilter.Disabled => query.Where(b => b.User!.Status == UserStatus.Disabled),
            _ => query
        };

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderBy(b => b.DisplayName)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(b => new
            {
                b.Id,
                UserId = b.User!.Id,
                b.DisplayName,
                b.User.MemberNo,
                b.User.Email,
                b.User.ClassName,
                b.User.Role,
                b.User.Status,
                Active = b.Loans.Count(l => l.ReturnedAt == null),
                Overdue = b.Loans.Count(l => l.ReturnedAt == null && l.DueAt < now)
            })
            .ToListAsync(ct);

        var ids = rows.Select(r => r.Id).ToList();
        var events = await db.ReputationEvents.AsNoTracking()
            .Where(e => ids.Contains(e.BorrowerId))
            .OrderBy(e => e.Id)
            .Select(e => new { e.BorrowerId, e.Delta })
            .ToListAsync(ct);
        var reputation = events.GroupBy(e => e.BorrowerId)
            .ToDictionary(g => g.Key, g => CirculationService.ComputeReputation(g.Select(x => x.Delta), policy));

        return (rows.Select(r => new MemberRow(r.UserId, r.Id, r.DisplayName, r.MemberNo, r.Email, r.ClassName,
            r.Role, r.Status, r.Active, r.Overdue, reputation.GetValueOrDefault(r.Id, policy.BaseReputation))).ToList(), total);
    }

    /// <summary>
    /// Üye oluşturur. Şifre tahmin edilemez, rastgele üretilir ve yalnızca bir kez döner;
    /// üye ilk girişte değiştirmek zorundadır.
    /// </summary>
    public async Task<CreatedMember> CreateAsync(NewMember input, bool actorIsAdmin, CancellationToken ct = default)
    {
        var name = input.DisplayName?.Trim();
        if (string.IsNullOrWhiteSpace(name)) throw new MemberException("displayName", "Ad gerekli.");
        var memberNo = Clean(input.MemberNo);
        var email = Clean(input.Email)?.ToLowerInvariant();
        if (memberNo is null && email is null)
            throw new MemberException("memberNo", "Üye numarası veya e-posta gerekli (giriş için).");
        if (email is not null && !email.Contains('@')) throw new MemberException("email", "E-posta geçersiz.");
        CheckRole(input.Role, actorIsAdmin);
        if (memberNo is not null && await db.Users.AnyAsync(u => u.MemberNo == memberNo, ct))
            throw new MemberException("memberNo", "Bu üye numarası kullanılıyor.");
        if (email is not null && await db.Users.AnyAsync(u => u.Email == email, ct))
            throw new MemberException("email", "Bu e-posta kullanılıyor.");

        var temp = GeneratePassword();
        var user = new User
        {
            DisplayName = name,
            MemberNo = memberNo,
            Email = email,
            ClassName = Clean(input.ClassName),
            Role = input.Role,
            PasswordHash = "",
            Status = UserStatus.Active,
            MustChangePassword = true,
            CreatedAt = clock.GetUtcNow()
        };
        user.PasswordHash = passwords.Hash(user, temp);
        var borrower = new Borrower { User = user, DisplayName = name };
        db.Users.Add(user);
        db.Borrowers.Add(borrower);
        await db.SaveChangesAsync(ct);
        return new CreatedMember(user.Id, borrower.Id, temp);
    }

    public async Task UpdateAsync(int userId, MemberUpdate input, bool actorIsAdmin, int actorId, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new MemberException("id", "Üye bulunamadı.");
        var borrower = await db.Borrowers.FirstAsync(b => b.UserId == userId, ct);

        // Yönetici olmayan biri yöneticiyi/kütüphaneciyi değiştiremez.
        if (!actorIsAdmin && user.Role is Roles.Admin or Roles.Librarian)
            throw new MemberException("role", "Bu üyeyi sadece yönetici düzenleyebilir.");

        if (input.DisplayName is not null)
        {
            var name = input.DisplayName.Trim();
            if (name.Length == 0) throw new MemberException("displayName", "Ad gerekli.");
            user.DisplayName = borrower.DisplayName = name;
        }
        if (input.ClassName is not null) user.ClassName = Clean(input.ClassName);
        var stampRotated = false;
        if (input.Role is not null && input.Role != user.Role)
        {
            CheckRole(input.Role, actorIsAdmin);
            if (userId == actorId) throw new MemberException("role", "Kendi rolünü değiştiremezsin.");
            await EnsureNotLastAdminAsync(user, ct);
            user.Role = input.Role;
            user.RotateSecurityStamp();
            stampRotated = true;
        }
        if (input.Status is { } status && status != user.Status)
        {
            if (userId == actorId) throw new MemberException("status", "Kendi hesabını kapatamazsın.");
            if (status != UserStatus.Active) await EnsureNotLastAdminAsync(user, ct);
            user.Status = status;
            user.RotateSecurityStamp();
            stampRotated = true;
        }
        if (input.ExtraPermissions is not null)
        {
            var unknown = input.ExtraPermissions.Except(Permissions.All).ToList();
            if (unknown.Count > 0) throw new MemberException("extraPermissions", $"Bilinmeyen izin: {string.Join(", ", unknown)}");
            if (!actorIsAdmin && input.ExtraPermissions.Any(p => p is Permissions.SettingsWrite or Permissions.ServerManage))
                throw new MemberException("extraPermissions", "Bu izinleri sadece yönetici verebilir.");
            var joined = string.Join(',', input.ExtraPermissions.Distinct());
            if (joined != user.ExtraPermissions)
            {
                user.RotateSecurityStamp();
                stampRotated = true;
            }
            user.ExtraPermissions = joined;
        }
        if (input.ClearMaxActiveLoans) borrower.MaxActiveLoans = null;
        else if (input.MaxActiveLoans is { } max)
        {
            if (max is < 0 or > 100) throw new MemberException("maxActiveLoans", "Ödünç sınırı 0–100 arasında olmalı.");
            borrower.MaxActiveLoans = max;
        }

        await db.SaveChangesAsync(ct);
        if (stampRotated) stampCache?.Invalidate(user.Id);
    }

    public async Task<string> ResetPasswordAsync(int userId, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new MemberException("id", "Üye bulunamadı.");
        var temp = GeneratePassword();
        user.PasswordHash = passwords.Hash(user, temp);
        user.MustChangePassword = true;
        user.RotateSecurityStamp();
        await db.SaveChangesAsync(ct);
        stampCache?.Invalidate(user.Id);
        return temp;
    }

    private async Task EnsureNotLastAdminAsync(User user, CancellationToken ct)
    {
        if (user.Role != Roles.Admin) return;
        var admins = await db.Users.CountAsync(u => u.Role == Roles.Admin && u.Status == UserStatus.Active, ct);
        if (admins <= 1) throw new MemberException("role", "Son yönetici kaldırılamaz.");
    }

    private static void CheckRole(string role, bool actorIsAdmin)
    {
        if (!KnownRoles.Contains(role)) throw new MemberException("role", "Bilinmeyen rol.");
        if (!actorIsAdmin && role is Roles.Admin or Roles.Librarian)
            throw new MemberException("role", "Bu rolü sadece yönetici verebilir.");
    }

    /// <summary>Okunması kolay 10 karakter (karışan 0/O, 1/l/I yok).</summary>
    public static string GeneratePassword()
    {
        const string alphabet = "abcdefghjkmnpqrstuvwxyz23456789";
        return string.Create(10, 0, (span, _) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        });
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
