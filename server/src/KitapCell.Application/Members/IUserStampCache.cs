namespace KitapCell.Application.Members;

public interface IUserStampCache
{
    Task<bool> IsValidAsync(int userId, string stamp, Func<CancellationToken, Task<(bool Active, string? Stamp)>> loader, CancellationToken ct = default);
    void Invalidate(int userId);
}
