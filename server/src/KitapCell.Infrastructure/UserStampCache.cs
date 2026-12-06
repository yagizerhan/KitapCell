using KitapCell.Application.Members;
using Microsoft.Extensions.Caching.Memory;

namespace KitapCell.Infrastructure;

public sealed class UserStampCache(IMemoryCache cache) : IUserStampCache
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);
    private sealed record Entry(bool Active, string? Stamp);

    private static string Key(int userId) => $"user-stamp:{userId}";

    public async Task<bool> IsValidAsync(int userId, string stamp, Func<CancellationToken, Task<(bool Active, string? Stamp)>> loader, CancellationToken ct = default)
    {
        if (!cache.TryGetValue<Entry>(Key(userId), out var entry) || entry is null)
        {
            var (active, currentStamp) = await loader(ct);
            entry = new Entry(active, currentStamp);
            cache.Set(Key(userId), entry, Ttl);
        }
        return entry.Active && string.Equals(entry.Stamp, stamp, StringComparison.Ordinal);
    }

    public void Invalidate(int userId) => cache.Remove(Key(userId));
}
