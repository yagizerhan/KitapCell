using KitapCell.Application.Circulation;
using KitapCell.Application.Catalog;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record NewCopies(int Count, string? Location);

public sealed record InventoryCopy(int Id, string Barcode, int WorkId, string Title, string? Location, CopyStatus Status);

public sealed record InventoryApply(IReadOnlyList<int> MarkLost, IReadOnlyList<int> MarkFound);

public sealed record CopyLabel(string Barcode, string Title, string? Author, string? Location);

public sealed record CategoryInput(string Name, string? Icon, int? SortOrder);

/// <summary>Katalog düzenleme: eser, kopya ve kategori işlemleri.</summary>
public static class CatalogAdminEndpoints
{
    public static void MapCatalogAdminEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("").WithTags("Katalog");

        g.MapPut("/works/{id:int}", async (int id, WorkUpdate body, CatalogService catalog, CancellationToken ct) =>
            await Run(async () => { await catalog.UpdateAsync(id, body, ct); return Results.NoContent(); }))
            .RequireAuthorization(Permissions.CatalogWrite)
            .Audited("catalog.work.update");

        g.MapDelete("/works/{id:int}", async (int id, CatalogService catalog, FileStore files, KitapCellDbContext db,
            CancellationToken ct) => await Run(async () =>
            {
                var removed = await catalog.DeleteAsync(id, ct);
                foreach (var (path, sha) in removed)
                    if (!await db.DigitalFiles.AnyAsync(f => f.Sha256 == sha, ct)) files.DeleteIfExists(path);
                return Results.NoContent();
            }))
            .RequireAuthorization(Permissions.CatalogDelete)
            .Audited("catalog.work.delete");

        g.MapPost("/editions/{id:int}/copies", async (int id, NewCopies body, CatalogService catalog, CirculationService circulation,
            SettingsStore settings, KitapCellDbContext db, CancellationToken ct) => await Run(async () =>
            {
                var barcodes = await catalog.AddCopiesAsync(id, body.Count, body.Location, ct);
                var workId = await db.Editions.Where(e => e.Id == id).Select(e => e.WorkId).FirstAsync(ct);
                await circulation.SyncWorkAsync(workId, await settings.GetLoanPolicyAsync(ct), ct);
                return Results.Ok(new { barcodes });
            }))
            .RequireAuthorization(Permissions.CatalogWrite)
            .Audited("catalog.copy.add");

        g.MapPatch("/copies/{id:int}", async (int id, CopyUpdate body, CatalogService catalog, CirculationService circulation,
            SettingsStore settings, CancellationToken ct) => await Run(async () =>
            {
                await catalog.UpdateCopyAsync(id, body, ct);
                await circulation.SyncCopyAsync(id, await settings.GetLoanPolicyAsync(ct), ct);
                return Results.NoContent();
            }))
            .RequireAuthorization(Permissions.CatalogWrite)
            .Audited("catalog.copy.update", details: a => a.OfType<KitapCell.Application.Catalog.CopyUpdate>().FirstOrDefault()?.Status.ToString());

        g.MapDelete("/copies/{id:int}", async (int id, CatalogService catalog, CancellationToken ct) =>
            await Run(async () => Results.Ok(new { deleted = await catalog.DeleteCopyAsync(id, ct) })))
            .RequireAuthorization(Permissions.CatalogDelete)
            .Audited("catalog.copy.delete");

        // Etiket yazdırma için barkodların kitap bilgisi (en fazla 500).
        g.MapGet("/copies/labels", async (string? barcodes, KitapCellDbContext db) =>
        {
            var codes = (barcodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(c => c.ToUpperInvariant()).Distinct().Take(500).ToList();
            var rows = await db.Copies.AsNoTracking().Where(c => codes.Contains(c.Barcode))
                .Select(c => new CopyLabel(c.Barcode, c.Edition!.Work!.Title,
                    c.Edition.Work.Authors.OrderBy(a => a.Position).Select(a => a.Author!.Name).FirstOrDefault(), c.Location))
                .ToListAsync();
            return Results.Ok(rows.OrderBy(r => codes.IndexOf(r.Barcode)));
        }).RequireAuthorization(Permissions.CatalogWrite);

        // Katalog dışa aktarma: her kopya bir satır (kopyası olmayan eser tek satır). Excel için UTF-8 BOM + ';'.
        g.MapGet("/works/export.csv", async (KitapCellDbContext db) =>
        {
            var works = await db.Works.AsNoTracking().OrderBy(w => w.SearchText)
                .Select(w => new
                {
                    w.Id, w.Title, w.Subtitle, Category = w.Category!.Name, w.FirstPublishedYear, w.Language, w.RatingAvg,
                    Authors = w.Authors.OrderBy(a => a.Position).Select(a => a.Author!.Name).ToList(),
                    Editions = w.Editions.Select(e => new
                    {
                        e.Isbn13, e.Publisher, e.PublishedYear, e.PageCount, HasFile = e.Files.Any(),
                        Copies = e.Copies.OrderBy(c => c.Barcode).Select(c => new { c.Barcode, c.Location, c.Status }).ToList()
                    }).ToList()
                })
                .AsSplitQuery()
                .ToListAsync();

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Barkod;Kitap;Alt başlık;Yazarlar;Kategori;ISBN;Yayınevi;Basım yılı;İlk yayın;Sayfa;Dil;Raf;Durum;E-kitap;Puan");
            string Line(params object?[] cells) => string.Join(';', cells.Select(c => ReportEndpoints.Csv(c?.ToString())));
            foreach (var w in works)
            {
                var authors = string.Join(", ", w.Authors);
                var rating = w.RatingAvg > 0 ? w.RatingAvg.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("tr-TR")) : "";
                if (w.Editions.Count == 0)
                    sb.AppendLine(Line("", w.Title, w.Subtitle, authors, w.Category, "", "", "", w.FirstPublishedYear, "", w.Language, "", "kopya yok", "", rating));
                foreach (var e in w.Editions)
                {
                    var file = e.HasFile ? "var" : "";
                    if (e.Copies.Count == 0)
                        sb.AppendLine(Line("", w.Title, w.Subtitle, authors, w.Category, e.Isbn13, e.Publisher, e.PublishedYear, w.FirstPublishedYear, e.PageCount, w.Language, "", "kopya yok", file, rating));
                    foreach (var c in e.Copies)
                        sb.AppendLine(Line(c.Barcode, w.Title, w.Subtitle, authors, w.Category, e.Isbn13, e.Publisher, e.PublishedYear, w.FirstPublishedYear, e.PageCount, w.Language, c.Location, CopyStatusText(c.Status), file, rating));
                }
            }
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"katalog-{DateTime.Now:yyyy-MM-dd}.csv");
        }).RequireAuthorization(Permissions.CatalogWrite);

        // ── Raf sayımı (envanter) ───────────────────────────────────────────
        // Sayım tarayıcıda yürür (okutulanlar cihazda saklanır); sunucu kopya listesini verir ve sonucu uygular.
        g.MapGet("/inventory", async (KitapCellDbContext db) =>
            Results.Ok(await db.Copies.AsNoTracking().Where(c => c.Status != CopyStatus.Withdrawn)
                .OrderBy(c => c.Location).ThenBy(c => c.Barcode)
                .Select(c => new InventoryCopy(c.Id, c.Barcode, c.Edition!.WorkId, c.Edition.Work!.Title, c.Location, c.Status))
                .ToListAsync()))
            .RequireAuthorization(Permissions.CatalogWrite);

        // Sayım sonucu: okutulmayanları kayıp, kayıp/hasarlı olup okutulanları rafta yap. Ödünçtekilere dokunulmaz.
        g.MapPost("/inventory/apply", async (InventoryApply body, KitapCellDbContext db) =>
        {
            var ids = body.MarkLost.Concat(body.MarkFound).Distinct().ToList();
            if (ids.Count > 20000) return Results.Problem(title: "Çok fazla kayıt.", statusCode: 400);
            var copies = await db.Copies.Where(c => ids.Contains(c.Id)).ToListAsync();
            int lost = 0, found = 0;
            foreach (var c in copies)
            {
                if (body.MarkLost.Contains(c.Id) && c.Status == CopyStatus.Available) { c.Status = CopyStatus.Lost; lost++; }
                else if (body.MarkFound.Contains(c.Id) && c.Status is CopyStatus.Lost or CopyStatus.Damaged) { c.Status = CopyStatus.Available; found++; }
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { lost, found });
        }).RequireAuthorization(Permissions.CatalogWrite)
            .Audited("inventory.apply", details: a => a.OfType<InventoryApply>().FirstOrDefault() is { } x ? $"kayıp {x.MarkLost.Count}, bulundu {x.MarkFound.Count}" : null);

        // ── Kategoriler ─────────────────────────────────────────────────────
        g.MapPost("/categories", async (CategoryInput body, KitapCellDbContext db) =>
        {
            var name = body.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 60) return Results.Problem(title: "Kategori adı 1–60 karakter olmalı.", statusCode: 400);
            if (await db.Categories.AnyAsync(c => c.Name == name)) return Results.Problem(title: "Bu adla bir kategori var.", statusCode: 409);
            var order = body.SortOrder ?? (await db.Categories.MaxAsync(c => (int?)c.SortOrder) ?? 0) + 1;
            var cat = new Category { Name = name, Icon = string.IsNullOrWhiteSpace(body.Icon) ? "book" : body.Icon.Trim(), SortOrder = order };
            db.Categories.Add(cat);
            await db.SaveChangesAsync();
            return Results.Ok(new CategoryDto(cat.Id, cat.Name, cat.Icon, 0));
        }).RequireAuthorization(Permissions.SettingsWrite)
            .Audited("category.create", details: a => a.OfType<CategoryInput>().FirstOrDefault()?.Name);

        g.MapPatch("/categories/{id:int}", async (int id, CategoryInput body, KitapCellDbContext db) =>
        {
            var cat = await db.Categories.FirstOrDefaultAsync(c => c.Id == id);
            if (cat is null) return Results.NotFound();
            var name = body.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 60) return Results.Problem(title: "Kategori adı 1–60 karakter olmalı.", statusCode: 400);
            if (await db.Categories.AnyAsync(c => c.Name == name && c.Id != id)) return Results.Problem(title: "Bu adla bir kategori var.", statusCode: 409);
            cat.Name = name;
            if (!string.IsNullOrWhiteSpace(body.Icon)) cat.Icon = body.Icon.Trim();
            if (body.SortOrder is not null) cat.SortOrder = body.SortOrder.Value;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization(Permissions.SettingsWrite)
            .Audited("category.update", details: a => a.OfType<CategoryInput>().FirstOrDefault()?.Name);

        g.MapDelete("/categories/{id:int}", async (int id, KitapCellDbContext db) =>
        {
            var cat = await db.Categories.FirstOrDefaultAsync(c => c.Id == id);
            if (cat is null) return Results.NotFound();
            if (await db.Works.AnyAsync(w => w.CategoryId == id))
                return Results.Problem(title: "Bu kategoride kitap var; önce kitapları başka kategoriye taşıyın.", statusCode: 409);
            if (await db.Categories.CountAsync() == 1) return Results.Problem(title: "En az bir kategori kalmalı.", statusCode: 409);
            db.Categories.Remove(cat);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization(Permissions.SettingsWrite)
            .Audited("category.delete");
    }

    private static string CopyStatusText(CopyStatus s) => s switch
    {
        CopyStatus.Available => "Rafta", CopyStatus.OnLoan => "Ödünçte", CopyStatus.OnHold => "Ayırtıldı",
        CopyStatus.Lost => "Kayıp", CopyStatus.Damaged => "Hasarlı", _ => "Kayıttan düşüldü"
    };

    private static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (KeyNotFoundException) { return Results.NotFound(); }
        catch (CatalogValidationException ex) { return Results.ValidationProblem(ex.Errors.ToDictionary(), title: "Bilgileri kontrol edin."); }
        catch (CatalogConflictException ex) { return Results.Problem(title: ex.Message, statusCode: 409); }
    }
}
