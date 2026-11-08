using KitapCell.Application.Members;
using KitapCell.Domain;
using Microsoft.AspNetCore.Identity;

namespace KitapCell.Infrastructure;

public sealed class PasswordService(IPasswordHasher<User> hasher) : IPasswordService
{
    public string Hash(User user, string password) => hasher.HashPassword(user, password);

    public bool Verify(User user, string password) =>
        hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
}
