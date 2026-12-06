using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Application;

/// <summary>Uygulama katmanının veritabanına bakışı. Gerçeklemesi Infrastructure'da.</summary>
public interface IAppDbContext
{
    DbSet<Work> Works { get; }
    DbSet<Author> Authors { get; }
    DbSet<WorkAuthor> WorkAuthors { get; }
    DbSet<Category> Categories { get; }
    DbSet<Edition> Editions { get; }
    DbSet<Copy> Copies { get; }
    DbSet<DigitalFile> DigitalFiles { get; }
    DbSet<Borrower> Borrowers { get; }
    DbSet<Loan> Loans { get; }
    DbSet<Fine> Fines { get; }
    DbSet<ReputationEvent> ReputationEvents { get; }
    DbSet<User> Users { get; }
    DbSet<Setting> Settings { get; }
    DbSet<ReadingProgress> ReadingProgress { get; }
    DbSet<Hold> Holds { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<UserBook> UserBooks { get; }
    DbSet<ReadingGoal> ReadingGoals { get; }
    DbSet<ReadThrough> ReadThroughs { get; }
    DbSet<Annotation> Annotations { get; }
    DbSet<BookList> BookLists { get; }
    DbSet<BookListItem> BookListItems { get; }
    DbSet<Series> Series { get; }
    DbSet<Tag> Tags { get; }
    DbSet<WorkTag> WorkTags { get; }
    DbSet<ReadingDay> ReadingDays { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<Activity> Activities { get; }
    DbSet<ActivityLike> ActivityLikes { get; }
    DbSet<ActivityComment> ActivityComments { get; }
    DbSet<Follow> Follows { get; }
    DbSet<KosyncProgress> KosyncProgress { get; }
    DbSet<UserP2pProfile> UserP2pProfiles { get; }
    DbSet<SharedSpace> SharedSpaces { get; }
    DbSet<SpaceInvite> SpaceInvites { get; }
    DbSet<SpacePeer> SpacePeers { get; }
    DbSet<SharedSpaceBook> SharedSpaceBooks { get; }
    DbSet<SharedSpaceMember> SharedSpaceMembers { get; }
    DbSet<SharedSpaceSocialEntry> SharedSpaceSocialEntries { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default);
}
