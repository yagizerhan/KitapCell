using KitapCell.Domain;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Infrastructure.Data;

/// <summary>SQLite FTS5 tam metin arama yardımcıları.</summary>
public static class FtsSearch
{
    public static string? BuildQuery(string? raw)
    {
        var words = TextFold.Fold(raw).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? null : string.Join(' ', words.Select(w => $"\"{w}\"*"));
    }

    public static IQueryable<Work> SearchWorks(this KitapCellDbContext db, string ftsQuery) =>
        db.Works
            .FromSqlInterpolated($"SELECT w.* FROM \"Works\" AS w WHERE w.\"Id\" IN (SELECT rowid FROM \"WorksFts\" WHERE \"WorksFts\" MATCH {ftsQuery})")
            .AsNoTracking();
}
