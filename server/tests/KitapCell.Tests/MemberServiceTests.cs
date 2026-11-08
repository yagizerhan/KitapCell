using KitapCell.Application.Members;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Tests;

public sealed class MemberServiceTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly KitapCellDbContext _db;
    private readonly PasswordService _passwords = new(new PasswordHasher<User>());
    private readonly MemberService _sut;
    private readonly int _adminId;

    public MemberServiceTests()
    {
        _conn.Open();
        _db = new KitapCellDbContext(new DbContextOptionsBuilder<KitapCellDbContext>().UseSqlite(_conn).Options);
        _db.Database.Migrate();
        var admin = new User { DisplayName = "Yönetici", Email = "admin@example.test", Role = Roles.Admin, PasswordHash = "" };
        _db.Users.Add(admin);
        _db.Borrowers.Add(new Borrower { User = admin, DisplayName = admin.DisplayName });
        _db.SaveChanges();
        _adminId = admin.Id;
        _sut = new MemberService(_db, _passwords, TimeProvider.System);
    }

    [Fact]
    public async Task Create_returns_one_time_password_that_must_be_changed()
    {
        var created = await _sut.CreateAsync(new NewMember("Mert Kaya", "1284", null, "10-B", Roles.Member), actorIsAdmin: false);

        var user = await _db.Users.SingleAsync(u => u.Id == created.Id);
        Assert.Equal(10, created.TemporaryPassword.Length);
        Assert.True(user.MustChangePassword);
        Assert.True(_passwords.Verify(user, created.TemporaryPassword));
        Assert.NotEqual("1284", created.TemporaryPassword);
        Assert.True(await _db.Borrowers.AnyAsync(b => b.UserId == user.Id));
    }

    [Fact]
    public async Task Duplicate_member_number_is_rejected()
    {
        await _sut.CreateAsync(new NewMember("Mert Kaya", "1284", null, null, Roles.Member), false);
        var ex = await Assert.ThrowsAsync<MemberException>(() =>
            _sut.CreateAsync(new NewMember("Başka Biri", "1284", null, null, Roles.Member), false));
        Assert.Equal("memberNo", ex.Field);
    }

    [Fact]
    public async Task Only_admin_can_grant_librarian_role()
    {
        var ex = await Assert.ThrowsAsync<MemberException>(() =>
            _sut.CreateAsync(new NewMember("Ayşe", null, "ayse@example.test", null, Roles.Librarian), actorIsAdmin: false));
        Assert.Equal("role", ex.Field);

        var ok = await _sut.CreateAsync(new NewMember("Ayşe", null, "ayse@example.test", null, Roles.Librarian), actorIsAdmin: true);
        Assert.Equal(Roles.Librarian, (await _db.Users.SingleAsync(u => u.Id == ok.Id)).Role);
    }

    [Fact]
    public async Task Last_admin_cannot_be_demoted_or_disabled()
    {
        var other = await _sut.CreateAsync(new NewMember("İkinci", null, "iki@example.test", null, Roles.Admin), true);

        await _sut.UpdateAsync(other.Id, new MemberUpdate(null, null, Roles.Member, null, null, null), true, _adminId);
        var ex = await Assert.ThrowsAsync<MemberException>(() =>
            _sut.UpdateAsync(_adminId, new MemberUpdate(null, null, null, UserStatus.Disabled, null, null), true, other.Id));
        Assert.Equal("role", ex.Field);
    }

    [Fact]
    public async Task Role_change_rotates_security_stamp()
    {
        var created = await _sut.CreateAsync(new NewMember("Mert Kaya", "1284", null, null, Roles.Member), true);
        var before = (await _db.Users.AsNoTracking().SingleAsync(u => u.Id == created.Id)).SecurityStamp;

        await _sut.UpdateAsync(created.Id, new MemberUpdate(null, null, Roles.Volunteer, null, null, null), true, _adminId);

        Assert.NotEqual(before, (await _db.Users.AsNoTracking().SingleAsync(u => u.Id == created.Id)).SecurityStamp);
    }

    [Fact]
    public async Task Max_loans_override_can_be_set_and_cleared()
    {
        var created = await _sut.CreateAsync(new NewMember("Öğretmen", "T1", null, null, Roles.Member), true);
        await _sut.UpdateAsync(created.Id, new MemberUpdate(null, null, null, null, null, 5), true, _adminId);
        Assert.Equal(5, (await _db.Borrowers.SingleAsync(b => b.UserId == created.Id)).MaxActiveLoans);

        await _sut.UpdateAsync(created.Id, new MemberUpdate(null, null, null, null, null, null, ClearMaxActiveLoans: true), true, _adminId);
        Assert.Null((await _db.Borrowers.AsNoTracking().SingleAsync(b => b.UserId == created.Id)).MaxActiveLoans);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
