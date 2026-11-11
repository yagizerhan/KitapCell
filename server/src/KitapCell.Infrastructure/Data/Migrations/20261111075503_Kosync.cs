using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KitapCell.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Kosync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KosyncKeyHash",
                table: "Users",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PartialMd5",
                table: "DigitalFiles",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "KosyncProgress",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    Document = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Progress = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    Percentage = table.Column<double>(type: "REAL", nullable: false),
                    Device = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    DeviceId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KosyncProgress", x => new { x.UserId, x.Document });
                    table.ForeignKey(
                        name: "FK_KosyncProgress_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DigitalFiles_PartialMd5",
                table: "DigitalFiles",
                column: "PartialMd5");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KosyncProgress");

            migrationBuilder.DropIndex(
                name: "IX_DigitalFiles_PartialMd5",
                table: "DigitalFiles");

            migrationBuilder.DropColumn(
                name: "KosyncKeyHash",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PartialMd5",
                table: "DigitalFiles");
        }
    }
}
