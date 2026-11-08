using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KitapCell.Infrastructure.Data;

/// <summary>Sadece `dotnet ef migrations` için.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<KitapCellDbContext>
{
    public KitapCellDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<KitapCellDbContext>()
            .UseSqlite("Data Source=design-time.db")
            .Options;
        return new KitapCellDbContext(options);
    }
}
