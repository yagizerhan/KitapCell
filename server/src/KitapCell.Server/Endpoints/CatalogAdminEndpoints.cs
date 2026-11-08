using KitapCell.Application.Catalog;
using KitapCell.Domain;
using KitapCell.Infrastructure;
using KitapCell.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KitapCell.Server.Endpoints;

public sealed record NewCopies(int Count, string? Location);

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

        g.MapPost("/editions/{id:int}/copies", async (int id, NewCopies body, CatalogService catalog, CancellationToken ct) =>
            await Run(async () => Results.Ok(new { barcodes = await catalog.AddCopiesAsync(id, body.Count, body.Location, ct) })))
            .RequireAuthorization(Permissions.CatalogWrite)
            .Audited("catalog.copy.add");

        g.MapPatch("/copies/{id:int}", async (int id, CopyUpdate body, CatalogService catalog, CancellationToken ct) =>
            await Run(async () => { await catalog.UpdateCopyAsync(id, body, ct); return Results.NoContent(); }))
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

    private static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (KeyNotFoundException) { return Results.NotFound(); }
        catch (CatalogValidationException ex) { return Results.ValidationProblem(ex.Errors.ToDictionary(), title: "Bilgileri kontrol edin."); }
        catch (CatalogConflictException ex) { return Results.Problem(title: ex.Message, statusCode: 409); }
    }
}
