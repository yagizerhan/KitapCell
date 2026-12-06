using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KitapCell.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class WorksFts5 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE VIRTUAL TABLE IF NOT EXISTS "WorksFts" USING fts5(
                    "SearchText",
                    "Description",
                    content='Works',
                    content_rowid='Id',
                    tokenize='unicode61 remove_diacritics 2'
                );
                CREATE TRIGGER IF NOT EXISTS "Works_ai" AFTER INSERT ON "Works" BEGIN
                    INSERT INTO "WorksFts"(rowid, "SearchText", "Description")
                    VALUES (new."Id", new."SearchText", COALESCE(new."Description", ''));
                END;
                CREATE TRIGGER IF NOT EXISTS "Works_ad" AFTER DELETE ON "Works" BEGIN
                    INSERT INTO "WorksFts"("WorksFts", rowid, "SearchText", "Description")
                    VALUES ('delete', old."Id", old."SearchText", COALESCE(old."Description", ''));
                END;
                CREATE TRIGGER IF NOT EXISTS "Works_au" AFTER UPDATE ON "Works" BEGIN
                    INSERT INTO "WorksFts"("WorksFts", rowid, "SearchText", "Description")
                    VALUES ('delete', old."Id", old."SearchText", COALESCE(old."Description", ''));
                    INSERT INTO "WorksFts"(rowid, "SearchText", "Description")
                    VALUES (new."Id", new."SearchText", COALESCE(new."Description", ''));
                END;
                INSERT INTO "WorksFts"("WorksFts") VALUES('rebuild');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "Works_au";
                DROP TRIGGER IF EXISTS "Works_ad";
                DROP TRIGGER IF EXISTS "Works_ai";
                DROP TABLE IF EXISTS "WorksFts";
                """);
        }
    }
}
