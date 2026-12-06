using KitapCell.Application;
using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace KitapCell.Infrastructure.Data;

public sealed class KitapCellDbContext(DbContextOptions<KitapCellDbContext> options)
    : DbContext(options), IAppDbContext
{
    public DbSet<Work> Works => Set<Work>();
    public DbSet<Author> Authors => Set<Author>();
    public DbSet<WorkAuthor> WorkAuthors => Set<WorkAuthor>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Edition> Editions => Set<Edition>();
    public DbSet<Copy> Copies => Set<Copy>();
    public DbSet<DigitalFile> DigitalFiles => Set<DigitalFile>();
    public DbSet<Borrower> Borrowers => Set<Borrower>();
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<Fine> Fines => Set<Fine>();
    public DbSet<ReputationEvent> ReputationEvents => Set<ReputationEvent>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ReadingProgress> ReadingProgress => Set<ReadingProgress>();
    public DbSet<Hold> Holds => Set<Hold>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<UserBook> UserBooks => Set<UserBook>();
    public DbSet<ReadingGoal> ReadingGoals => Set<ReadingGoal>();
    public DbSet<ReadThrough> ReadThroughs => Set<ReadThrough>();
    public DbSet<Annotation> Annotations => Set<Annotation>();
    public DbSet<BookList> BookLists => Set<BookList>();
    public DbSet<BookListItem> BookListItems => Set<BookListItem>();
    public DbSet<Series> Series => Set<Series>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<WorkTag> WorkTags => Set<WorkTag>();
    public DbSet<ReadingDay> ReadingDays => Set<ReadingDay>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Activity> Activities => Set<Activity>();
    public DbSet<ActivityLike> ActivityLikes => Set<ActivityLike>();
    public DbSet<ActivityComment> ActivityComments => Set<ActivityComment>();
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<KosyncProgress> KosyncProgress => Set<KosyncProgress>();
    public DbSet<UserP2pProfile> UserP2pProfiles => Set<UserP2pProfile>();
    public DbSet<SharedSpace> SharedSpaces => Set<SharedSpace>();
    public DbSet<SpaceInvite> SpaceInvites => Set<SpaceInvite>();
    public DbSet<SpacePeer> SpacePeers => Set<SpacePeer>();
    public DbSet<SharedSpaceBook> SharedSpaceBooks => Set<SharedSpaceBook>();
    public DbSet<SharedSpaceMember> SharedSpaceMembers => Set<SharedSpaceMember>();
    public DbSet<SharedSpaceSocialEntry> SharedSpaceSocialEntries => Set<SharedSpaceSocialEntry>();

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is not null)
        {
            await action(cancellationToken);
            return;
        }
        await using var tx = await Database.BeginTransactionAsync(cancellationToken);
        await action(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is not null)
            return await action(cancellationToken);
        await using var tx = await Database.BeginTransactionAsync(cancellationToken);
        var result = await action(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return result;
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // SQLite DateTimeOffset'i doğal sıralayamaz; sayı olarak saklıyoruz. Bütün zamanlar UTC
        // yazıldığı için bu sayılar sıralanabilir ve karşılaştırılabilir.
        builder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        builder.Properties<DateTimeOffset?>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        builder.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Work>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(500);
            e.HasIndex(x => x.Title);
            // Katalogun varsayılan sıralaması ("yeni eklenen") ve ada göre sıralama tam tarama yapmasın.
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.SearchText);
            e.HasIndex(x => x.AuthorSort);
            e.Property(x => x.AuthorNames).HasMaxLength(2000);
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Series).WithMany().HasForeignKey(x => x.SeriesId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.SeriesId, x.SeriesIndex });
        });

        b.Entity<Series>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(300);
            e.Property(x => x.NameKey).HasMaxLength(300);
            e.HasIndex(x => x.NameKey).IsUnique();
        });

        b.Entity<Tag>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.NameKey).HasMaxLength(60);
            e.HasIndex(x => x.NameKey).IsUnique();
        });

        b.Entity<WorkTag>(e =>
        {
            e.HasKey(x => new { x.WorkId, x.TagId });
            e.HasIndex(x => x.TagId);
            e.HasOne(x => x.Work).WithMany(w => w.Tags).HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ReadThrough>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.WorkId });
            e.HasIndex(x => new { x.UserId, x.FinishedAt });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Work).WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(x => x.IsOpen);
        });

        b.Entity<Annotation>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.DigitalFileId });
            e.Property(x => x.Locator).HasMaxLength(2000);
            e.Property(x => x.Text).HasMaxLength(4000);
            e.Property(x => x.Note).HasMaxLength(4000);
            e.Property(x => x.Color).HasMaxLength(20);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.DigitalFile).WithMany().HasForeignKey(x => x.DigitalFileId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Notification>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            // Zil her dakika okunmamış sayısını sorar.
            e.HasIndex(x => new { x.UserId, x.ReadAt });
            e.HasIndex(x => new { x.UserId, x.Key }).IsUnique().HasFilter("\"Key\" IS NOT NULL");
            e.Property(x => x.Text).HasMaxLength(500);
            e.Property(x => x.Link).HasMaxLength(300);
            e.Property(x => x.Key).HasMaxLength(120);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Activity>(e =>
        {
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.Property(x => x.Excerpt).HasMaxLength(600);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Work).WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ActivityLike>(e =>
        {
            e.HasKey(x => new { x.ActivityId, x.UserId });
            e.HasOne(x => x.Activity).WithMany(a => a.Likes).HasForeignKey(x => x.ActivityId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ActivityComment>(e =>
        {
            e.HasIndex(x => x.ActivityId);
            e.Property(x => x.Text).HasMaxLength(1000);
            e.HasOne(x => x.Activity).WithMany(a => a.Comments).HasForeignKey(x => x.ActivityId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Follow>(e =>
        {
            e.HasKey(x => new { x.FollowerId, x.FolloweeId });
            e.HasIndex(x => x.FolloweeId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.FollowerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.FolloweeId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<KosyncProgress>(e =>
        {
            e.HasKey(x => new { x.UserId, x.Document });
            e.Property(x => x.Document).HasMaxLength(64);
            e.Property(x => x.Progress).HasMaxLength(2000);
            e.Property(x => x.Device).HasMaxLength(100);
            e.Property(x => x.DeviceId).HasMaxLength(100);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ReadingDay>(e =>
        {
            e.HasKey(x => new { x.UserId, x.Day });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BookList>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BookListItem>(e =>
        {
            e.HasKey(x => new { x.BookListId, x.WorkId });
            e.HasOne(x => x.BookList).WithMany(l => l.Items).HasForeignKey(x => x.BookListId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Work).WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Author>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(300);
            e.HasIndex(x => x.SortName);
        });

        b.Entity<WorkAuthor>(e =>
        {
            e.HasKey(x => new { x.WorkId, x.AuthorId, x.Role });
            e.HasOne(x => x.Work).WithMany(w => w.Authors).HasForeignKey(x => x.WorkId);
            e.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Edition>(e =>
        {
            e.HasIndex(x => x.Isbn13).IsUnique().HasFilter("\"Isbn13\" IS NOT NULL");
            e.HasOne(x => x.Work).WithMany(w => w.Editions).HasForeignKey(x => x.WorkId);
        });

        b.Entity<Copy>(e =>
        {
            e.HasIndex(x => x.Barcode).IsUnique();
            // "Rafta / ödünçte" filtreleri ve kopya sayıları baskı + durumla arar.
            e.HasIndex(x => new { x.EditionId, x.Status });
            e.HasOne(x => x.Edition).WithMany(ed => ed.Copies).HasForeignKey(x => x.EditionId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DigitalFile>(e =>
        {
            e.HasIndex(x => x.Sha256);
            e.HasIndex(x => x.PartialMd5);
            e.HasOne(x => x.Edition).WithMany(ed => ed.Files).HasForeignKey(x => x.EditionId);
        });

        b.Entity<Borrower>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("\"UserId\" IS NOT NULL");
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Loan>(e =>
        {
            // Bir kopyanın aynı anda en fazla bir açık ödüncü olabilir.
            e.HasIndex(x => x.CopyId).IsUnique().HasFilter("\"ReturnedAt\" IS NULL").HasDatabaseName("IX_Loans_OpenCopy");
            e.HasIndex(x => new { x.BorrowerId, x.ReturnedAt });
            // Raporlar ve "bugün" sayıları tarih aralığıyla arar.
            e.HasIndex(x => x.LoanedAt);
            e.HasIndex(x => x.ReturnedAt);
            e.HasOne(x => x.Copy).WithMany().HasForeignKey(x => x.CopyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Borrower).WithMany(br => br.Loans).HasForeignKey(x => x.BorrowerId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.IsOpen);
        });

        b.Entity<Fine>(e =>
        {
            e.HasOne(x => x.Loan).WithMany().HasForeignKey(x => x.LoanId);
            e.Ignore(x => x.IsOutstanding);
        });

        b.Entity<ReputationEvent>(e =>
            e.HasOne(x => x.Borrower).WithMany(br => br.ReputationEvents).HasForeignKey(x => x.BorrowerId));

        b.Entity<User>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique().HasFilter("\"Email\" IS NOT NULL");
            e.HasIndex(x => x.MemberNo).IsUnique().HasFilter("\"MemberNo\" IS NOT NULL");
            e.Property(x => x.Role).HasMaxLength(40);
        });

        b.Entity<Setting>(e => e.HasKey(x => x.Key));

        b.Entity<Hold>(e =>
        {
            e.HasIndex(x => new { x.WorkId, x.CreatedAt });
            e.HasIndex(x => x.BorrowerId);
            // Bir kopya aynı anda en fazla bir etkin ayırtmaya ayrılabilir.
            e.HasIndex(x => x.CopyId).IsUnique()
                .HasFilter("\"CopyId\" IS NOT NULL AND \"FulfilledLoanId\" IS NULL AND \"CancelledAt\" IS NULL")
                .HasDatabaseName("IX_Holds_ActiveCopy");
            e.HasOne(x => x.Work).WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Borrower).WithMany().HasForeignKey(x => x.BorrowerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Copy).WithMany().HasForeignKey(x => x.CopyId).OnDelete(DeleteBehavior.SetNull);
            e.Ignore(x => x.IsActive);
            e.Ignore(x => x.IsReady);
        });

        b.Entity<UserBook>(e =>
        {
            e.HasKey(x => new { x.UserId, x.WorkId });
            e.HasIndex(x => new { x.WorkId, x.Rating });
            e.HasIndex(x => new { x.UserId, x.Status });
            e.Property(x => x.Review).HasMaxLength(4000);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Work).WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ReadingGoal>(e =>
        {
            e.HasKey(x => new { x.UserId, x.Year });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AuditLog>(e =>
        {
            e.HasIndex(x => x.At);
            e.Property(x => x.Action).HasMaxLength(80);
            e.Property(x => x.Target).HasMaxLength(200);
            e.Property(x => x.Details).HasMaxLength(4000);
        });

        b.Entity<ReadingProgress>(e =>
        {
            e.HasKey(x => new { x.UserId, x.DigitalFileId });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.DigitalFile).WithMany().HasForeignKey(x => x.DigitalFileId);
            e.Property(x => x.Locator).HasMaxLength(2000);
            e.HasIndex(x => new { x.UserId, x.UpdatedAt });
        });

        b.Entity<UserP2pProfile>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.PublicKey).HasMaxLength(300);
            e.Property(x => x.Fingerprint).HasMaxLength(32);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.Bio).HasMaxLength(500);
            e.HasIndex(x => x.PublicKey).IsUnique();
        });

        b.Entity<SharedSpace>(e =>
        {
            e.Property(x => x.SpaceKey).HasMaxLength(300);
            e.Property(x => x.TopicHash).HasMaxLength(128);
            e.Property(x => x.Name).HasMaxLength(160);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.HasIndex(x => x.TopicHash).IsUnique();
            e.HasIndex(x => x.SpaceKey);
        });

        b.Entity<SpaceInvite>(e =>
        {
            e.Property(x => x.Label).HasMaxLength(160);
            e.HasIndex(x => x.SharedSpaceId);
            e.HasOne(x => x.SharedSpace).WithMany(s => s.Invites).HasForeignKey(x => x.SharedSpaceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SpacePeer>(e =>
        {
            e.Property(x => x.NodeId).HasMaxLength(128);
            e.Property(x => x.DisplayName).HasMaxLength(160);
            e.Property(x => x.EndpointUrl).HasMaxLength(500);
            e.Property(x => x.LastError).HasMaxLength(500);
            e.HasIndex(x => new { x.SharedSpaceId, x.EndpointUrl }).IsUnique();
            e.HasOne(x => x.SharedSpace).WithMany(s => s.Peers).HasForeignKey(x => x.SharedSpaceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SharedSpaceBook>(e =>
        {
            e.Property(x => x.BookUid).HasMaxLength(80);
            e.Property(x => x.Title).HasMaxLength(500);
            e.Property(x => x.Subtitle).HasMaxLength(500);
            e.Property(x => x.Authors).HasMaxLength(2000);
            e.Property(x => x.Isbn).HasMaxLength(32);
            e.Property(x => x.CategoryName).HasMaxLength(120);
            e.Property(x => x.SeriesName).HasMaxLength(300);
            e.Property(x => x.Language).HasMaxLength(20);
            e.Property(x => x.FileSha256).HasMaxLength(64);
            e.Property(x => x.FileName).HasMaxLength(300);
            e.Property(x => x.CoverSha256).HasMaxLength(64);
            e.Property(x => x.SourceNodeId).HasMaxLength(128);
            e.Property(x => x.SourcePeerName).HasMaxLength(160);
            e.HasIndex(x => new { x.SharedSpaceId, x.BookUid }).IsUnique();
            e.HasIndex(x => new { x.SharedSpaceId, x.FileSha256 });
            e.HasOne(x => x.SharedSpace).WithMany(s => s.Books).HasForeignKey(x => x.SharedSpaceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SharedSpaceMember>(e =>
        {
            e.Property(x => x.UserPublicKey).HasMaxLength(300);
            e.Property(x => x.Fingerprint).HasMaxLength(32);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.Bio).HasMaxLength(500);
            e.HasIndex(x => new { x.SharedSpaceId, x.UserPublicKey }).IsUnique();
            e.HasOne(x => x.SharedSpace).WithMany(s => s.Members).HasForeignKey(x => x.SharedSpaceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SharedSpaceSocialEntry>(e =>
        {
            e.Property(x => x.EntryUid).HasMaxLength(120);
            e.Property(x => x.UserPublicKey).HasMaxLength(300);
            e.Property(x => x.UserDisplayName).HasMaxLength(120);
            e.Property(x => x.BookTitle).HasMaxLength(500);
            e.Property(x => x.BookAuthors).HasMaxLength(2000);
            e.Property(x => x.BookIsbn).HasMaxLength(32);
            e.Property(x => x.SharedBookUid).HasMaxLength(80);
            e.Property(x => x.Review).HasMaxLength(4000);
            e.Property(x => x.Signature).HasMaxLength(400);
            e.HasIndex(x => new { x.SharedSpaceId, x.EntryUid }).IsUnique();
            e.HasIndex(x => new { x.SharedSpaceId, x.UpdatedAt });
            e.HasOne(x => x.SharedSpace).WithMany(s => s.SocialEntries).HasForeignKey(x => x.SharedSpaceId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
