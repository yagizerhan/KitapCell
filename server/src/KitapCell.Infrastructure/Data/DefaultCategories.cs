using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Infrastructure.Data;

/// <summary>
/// Boş veritabanına konan başlangıç kategorileri. Kitap eklemek kategori gerektirdiği için
/// ilk açılışta en az bir kategori olmalı; kullanıcı sonradan Ayarlar'dan düzenler.
/// </summary>
public static class DefaultCategories
{
    public static readonly (string Name, string Icon)[] All =
    [
        ("Roman", "book-open"),
        ("Öykü", "feather"),
        ("Şiir", "pen-line"),
        ("Deneme", "notebook-pen"),
        ("Bilim kurgu", "rocket"),
        ("Tarih", "landmark"),
        ("Bilim", "flask-conical"),
        ("Felsefe", "brain"),
        ("Çocuk", "smile"),
        ("Ders kitabı", "graduation-cap"),
        ("Genel", "library"),
    ];

    public static async Task EnsureAsync(KitapCellDbContext db)
    {
        if (await db.Categories.AnyAsync()) return;
        var order = 1;
        foreach (var (name, icon) in All)
            db.Categories.Add(new Category { Name = name, Icon = icon, SortOrder = order++ });
        await db.SaveChangesAsync();
    }
}
