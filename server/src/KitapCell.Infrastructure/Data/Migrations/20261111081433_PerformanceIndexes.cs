using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KitapCell.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Copies_EditionId",
                table: "Copies");

            migrationBuilder.AddColumn<string>(
                name: "AuthorNames",
                table: "Works",
                type: "TEXT",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "AuthorSort",
                table: "Works",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Works_AuthorSort",
                table: "Works",
                column: "AuthorSort");

            migrationBuilder.CreateIndex(
                name: "IX_Works_CreatedAt",
                table: "Works",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Works_SearchText",
                table: "Works",
                column: "SearchText");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_ReadAt",
                table: "Notifications",
                columns: new[] { "UserId", "ReadAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Loans_LoanedAt",
                table: "Loans",
                column: "LoanedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Loans_ReturnedAt",
                table: "Loans",
                column: "ReturnedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Copies_EditionId_Status",
                table: "Copies",
                columns: new[] { "EditionId", "Status" });

            // Var olan kitapların yazar alanları: yazar sırasına göre adlar ve ilk yazarın sıralama adı.
            migrationBuilder.Sql("""
                UPDATE "Works" SET
                  "AuthorNames" = COALESCE((SELECT group_concat("Name", char(10)) FROM (
                      SELECT a."Name" FROM "WorkAuthors" wa JOIN "Authors" a ON a."Id" = wa."AuthorId"
                      WHERE wa."WorkId" = "Works"."Id" ORDER BY wa."Position")), ''),
                  "AuthorSort" = (SELECT a."SortName" FROM "WorkAuthors" wa JOIN "Authors" a ON a."Id" = wa."AuthorId"
                      WHERE wa."WorkId" = "Works"."Id" ORDER BY wa."Position" LIMIT 1);
                """);
            // Sorgu planlayıcısına tablo istatistikleri.
            migrationBuilder.Sql("ANALYZE;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Works_AuthorSort",
                table: "Works");

            migrationBuilder.DropIndex(
                name: "IX_Works_CreatedAt",
                table: "Works");

            migrationBuilder.DropIndex(
                name: "IX_Works_SearchText",
                table: "Works");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId_ReadAt",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Loans_LoanedAt",
                table: "Loans");

            migrationBuilder.DropIndex(
                name: "IX_Loans_ReturnedAt",
                table: "Loans");

            migrationBuilder.DropIndex(
                name: "IX_Copies_EditionId_Status",
                table: "Copies");

            migrationBuilder.DropColumn(
                name: "AuthorNames",
                table: "Works");

            migrationBuilder.DropColumn(
                name: "AuthorSort",
                table: "Works");

            migrationBuilder.CreateIndex(
                name: "IX_Copies_EditionId",
                table: "Copies",
                column: "EditionId");
        }
    }
}
