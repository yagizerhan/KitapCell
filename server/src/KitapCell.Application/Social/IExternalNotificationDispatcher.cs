using KitapCell.Domain;

namespace KitapCell.Application.Social;

public sealed record ExternalDispatchItem(int UserId, string? UserEmail, string UserName, NotificationType Type, string Text, string? Link);

public interface IExternalNotificationDispatcher
{
    Task DispatchAsync(IReadOnlyList<ExternalDispatchItem> items, CancellationToken ct = default);
}
