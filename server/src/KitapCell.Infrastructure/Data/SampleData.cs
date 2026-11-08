using KitapCell.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Infrastructure.Data;

/// <summary>
/// Geliştirme için örnek kütüphane (taslak ekranlardaki kitaplar). Sadece boş veritabanına,
/// sadece Development ortamında ya da --seed-sample ile eklenir.
/// </summary>
public static class SampleData
{
    public static async Task SeedAsync(KitapCellDbContext db, IPasswordHasher<User> hasher, TimeProvider clock)
    {
        if (await db.Works.AnyAsync()) return;
        var now = clock.GetUtcNow();

        var categories = new[]
        {
            new Category { Name = "Roman", Icon = "book-open", SortOrder = 1 },
            new Category { Name = "Bilim kurgu", Icon = "rocket", SortOrder = 2 },
            new Category { Name = "Tarih", Icon = "landmark", SortOrder = 3 },
            new Category { Name = "Bilim", Icon = "flask-conical", SortOrder = 4 },
            new Category { Name = "Genel", Icon = "library", SortOrder = 5 }
        };
        db.Categories.AddRange(categories);

        (string title, string author, int cat, int? year, int copies, string? isbn)[] books =
        [
            ("Kürk Mantolu Madonna", "Sabahattin Ali", 0, 1943, 3, null),
            ("Tutunamayanlar", "Oğuz Atay", 0, 1972, 1, null),
            ("Saatleri Ayarlama Enstitüsü", "Ahmet Hamdi Tanpınar", 0, 1961, 2, null),
            ("İnce Memed", "Yaşar Kemal", 0, 1955, 1, null),
            ("Aylak Adam", "Yusuf Atılgan", 0, 1959, 1, null),
            ("Dune", "Frank Herbert", 1, 1965, 2, null),
            ("Suç ve Ceza", "Fyodor Dostoyevski", 0, 1866, 4, null),
            ("1984", "George Orwell", 1, 1949, 2, null),
            ("Kuyucaklı Yusuf", "Sabahattin Ali", 0, 1937, 1, null),
            ("Şeker Portakalı", "José Mauro de Vasconcelos", 0, 1968, 5, null),
            ("Beyaz Zambaklar Ülkesinde", "Grigori Petrov", 4, 1923, 2, null),
            ("Vakıf", "Isaac Asimov", 1, 1951, 1, null)
        ];

        var authors = new Dictionary<string, Author>();
        var barcode = 400;
        foreach (var (title, authorName, cat, year, copyCount, isbn) in books)
        {
            if (!authors.TryGetValue(authorName, out var author))
            {
                var parts = authorName.Split(' ');
                author = new Author { Name = authorName, SortName = $"{parts[^1]}, {string.Join(' ', parts[..^1])}" };
                authors[authorName] = author;
            }

            var edition = new Edition { Isbn13 = isbn, PublishedYear = year, MetadataSource = MetadataSource.Manual };
            for (var i = 0; i < copyCount; i++)
                edition.Copies.Add(new Copy { Barcode = $"KC-{++barcode:00000}", Location = "A-03", Status = CopyStatus.Available, AcquiredAt = now });

            var work = new Work
            {
                Title = title,
                Category = categories[cat],
                FirstPublishedYear = year,
                CreatedAt = now,
                UpdatedAt = now,
                Authors = [new WorkAuthor { Author = author, Role = AuthorRole.Author }],
                Editions = [edition]
            };
            work.RefreshSearchText();
            db.Works.Add(work);
        }

        (string name, string no, string cls)[] members =
        [
            ("Mert Kaya", "1284", "10-B"), ("Elif Demir", "1107", "11-A"), ("Zeynep Arslan", "1032", "12-C"),
            ("Can Öztürk", "1190", "11-B"), ("Selin Koç", "1011", "12-A")
        ];
        foreach (var (name, no, cls) in members)
        {
            var user = new User
            {
                DisplayName = name, MemberNo = no, ClassName = cls, Role = Roles.Member,
                PasswordHash = "", Status = UserStatus.Active, CreatedAt = now, MustChangePassword = true
            };
            user.PasswordHash = hasher.HashPassword(user, no);
            db.Users.Add(user);
            db.Borrowers.Add(new Borrower { User = user, DisplayName = name });
        }

        await db.SaveChangesAsync();
    }
}
