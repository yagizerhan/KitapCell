using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KitapCell.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReadingAndCatalogPlus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Seri tablosu yoktu; alanda kalmış bir değer yabancı anahtarı bozmasın.
            migrationBuilder.Sql("UPDATE \"Works\" SET \"SeriesId\" = NULL, \"SeriesIndex\" = NULL WHERE \"SeriesId\" IS NOT NULL;");

            migrationBuilder.AddColumn<bool>(
                name: "HasSpoilers",
                table: "UserBooks",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsPrivate",
                table: "UserBooks",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "Annotations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    DigitalFileId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Locator = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    Text = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Note = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Color = table.Column<string>(type: "TEXT", maxLength: 20, nullable: true),
                    Percent = table.Column<double>(type: "REAL", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Annotations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Annotations_DigitalFiles_DigitalFileId",
                        column: x => x.DigitalFileId,
                        principalTable: "DigitalFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Annotations_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BookLists",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    IsPublic = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookLists", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BookLists_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReadThroughs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    WorkId = table.Column<int>(type: "INTEGER", nullable: false),
                    StartedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    FinishedAt = table.Column<long>(type: "INTEGER", nullable: true),
                    Abandoned = table.Column<bool>(type: "INTEGER", nullable: false),
                    Format = table.Column<int>(type: "INTEGER", nullable: false),
                    CurrentPage = table.Column<int>(type: "INTEGER", nullable: true),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadThroughs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReadThroughs_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ReadThroughs_Works_WorkId",
                        column: x => x.WorkId,
                        principalTable: "Works",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Series",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    NameKey = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Series", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Tags",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    NameKey = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tags", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BookListItems",
                columns: table => new
                {
                    BookListId = table.Column<int>(type: "INTEGER", nullable: false),
                    WorkId = table.Column<int>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    AddedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookListItems", x => new { x.BookListId, x.WorkId });
                    table.ForeignKey(
                        name: "FK_BookListItems_BookLists_BookListId",
                        column: x => x.BookListId,
                        principalTable: "BookLists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BookListItems_Works_WorkId",
                        column: x => x.WorkId,
                        principalTable: "Works",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WorkTags",
                columns: table => new
                {
                    WorkId = table.Column<int>(type: "INTEGER", nullable: false),
                    TagId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkTags", x => new { x.WorkId, x.TagId });
                    table.ForeignKey(
                        name: "FK_WorkTags_Tags_TagId",
                        column: x => x.TagId,
                        principalTable: "Tags",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WorkTags_Works_WorkId",
                        column: x => x.WorkId,
                        principalTable: "Works",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Works_SeriesId_SeriesIndex",
                table: "Works",
                columns: new[] { "SeriesId", "SeriesIndex" });

            migrationBuilder.CreateIndex(
                name: "IX_Annotations_DigitalFileId",
                table: "Annotations",
                column: "DigitalFileId");

            migrationBuilder.CreateIndex(
                name: "IX_Annotations_UserId_DigitalFileId",
                table: "Annotations",
                columns: new[] { "UserId", "DigitalFileId" });

            migrationBuilder.CreateIndex(
                name: "IX_BookListItems_WorkId",
                table: "BookListItems",
                column: "WorkId");

            migrationBuilder.CreateIndex(
                name: "IX_BookLists_UserId",
                table: "BookLists",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ReadThroughs_UserId_FinishedAt",
                table: "ReadThroughs",
                columns: new[] { "UserId", "FinishedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReadThroughs_UserId_WorkId",
                table: "ReadThroughs",
                columns: new[] { "UserId", "WorkId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReadThroughs_WorkId",
                table: "ReadThroughs",
                column: "WorkId");

            migrationBuilder.CreateIndex(
                name: "IX_Series_NameKey",
                table: "Series",
                column: "NameKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tags_NameKey",
                table: "Tags",
                column: "NameKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkTags_TagId",
                table: "WorkTags",
                column: "TagId");

            migrationBuilder.AddForeignKey(
                name: "FK_Works_Series_SeriesId",
                table: "Works",
                column: "SeriesId",
                principalTable: "Series",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Puanlar yarım yıldız birimine geçti: eski 1–5 → 2–10.
            migrationBuilder.Sql("UPDATE \"UserBooks\" SET \"Rating\" = \"Rating\" * 2 WHERE \"Rating\" IS NOT NULL;");
            // Var olan okuma durumlarından ilk okuma kayıtları (okuyorum / okudum / bıraktım).
            migrationBuilder.Sql("""
                INSERT INTO "ReadThroughs" ("UserId", "WorkId", "StartedAt", "FinishedAt", "Abandoned", "Format", "CurrentPage", "UpdatedAt")
                SELECT "UserId", "WorkId", "StartedAt",
                       CASE WHEN "Status" = 2 THEN "FinishedAt" WHEN "Status" = 3 THEN "UpdatedAt" ELSE NULL END,
                       CASE WHEN "Status" = 3 THEN 1 ELSE 0 END, 0, NULL, "UpdatedAt"
                FROM "UserBooks" WHERE "Status" IN (1, 2, 3);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"UserBooks\" SET \"Rating\" = (\"Rating\" + 1) / 2 WHERE \"Rating\" IS NOT NULL;");
            migrationBuilder.DropForeignKey(
                name: "FK_Works_Series_SeriesId",
                table: "Works");

            migrationBuilder.DropTable(
                name: "Annotations");

            migrationBuilder.DropTable(
                name: "BookListItems");

            migrationBuilder.DropTable(
                name: "ReadThroughs");

            migrationBuilder.DropTable(
                name: "Series");

            migrationBuilder.DropTable(
                name: "WorkTags");

            migrationBuilder.DropTable(
                name: "BookLists");

            migrationBuilder.DropTable(
                name: "Tags");

            migrationBuilder.DropIndex(
                name: "IX_Works_SeriesId_SeriesIndex",
                table: "Works");

            migrationBuilder.DropColumn(
                name: "HasSpoilers",
                table: "UserBooks");

            migrationBuilder.DropColumn(
                name: "IsPrivate",
                table: "UserBooks");
        }
    }
}
