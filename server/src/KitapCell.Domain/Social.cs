namespace KitapCell.Domain;

public enum NotificationType
{
    // Ödünç
    DueSoon = 0,
    Overdue = 1,
    HoldReady = 2,
    FineAdded = 3,
    // Sosyal
    NewFollower = 10,
    FriendStarted = 11,
    FriendFinished = 12,
    FriendRated = 13,
    FriendReviewed = 14,
    FriendList = 15,
    ActivityLiked = 16,
    ActivityComment = 17,
    // Katalog
    NewInSeries = 20,
    NewByAuthor = 21,
    WantedAvailable = 22,
}

/// <summary>
/// Menüdeki zilde görünen bildirim. <see cref="Key"/> aynı olayın iki kez bildirilmesini önler
/// ("due:15" gibi); arka plan taraması tekrar çalışsa da kişiye bir kez düşer.
/// </summary>
public class Notification
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public NotificationType Type { get; set; }
    public required string Text { get; set; }
    /// <summary>Uygulama içi yol: "/kitap/12", "/okur/5"</summary>
    public string? Link { get; set; }
    public int? ActorUserId { get; set; }
    public int? WorkId { get; set; }
    public string? Key { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public enum ActivityKind { Started = 0, Finished = 1, Rated = 2, Reviewed = 3, Abandoned = 4, WantToRead = 5, ListShared = 6, Followed = 7 }

/// <summary>Akışta görünen okuma olayı: "Ayşe Kürk Mantolu Madonna'yı bitirdi ★4,5".</summary>
public class Activity
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public ActivityKind Kind { get; set; }
    public int? WorkId { get; set; }
    public Work? Work { get; set; }
    public int? BookListId { get; set; }
    public int? TargetUserId { get; set; }
    /// <summary>Yarım yıldız birimi (1–10), puan verildiyse.</summary>
    public int? Rating { get; set; }
    /// <summary>Yorumun ilk birkaç yüz karakteri (sürpriz bozmayan, gizli olmayan yorumlarda).</summary>
    public string? Excerpt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<ActivityLike> Likes { get; set; } = [];
    public List<ActivityComment> Comments { get; set; } = [];
}

public class ActivityLike
{
    public long ActivityId { get; set; }
    public Activity? Activity { get; set; }
    public int UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class ActivityComment
{
    public long Id { get; set; }
    public long ActivityId { get; set; }
    public Activity? Activity { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public required string Text { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class Follow
{
    public int FollowerId { get; set; }
    public int FolloweeId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
