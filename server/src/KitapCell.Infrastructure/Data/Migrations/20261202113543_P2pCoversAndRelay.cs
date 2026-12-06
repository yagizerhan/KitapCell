using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KitapCell.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class P2pCoversAndRelay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RelayUrlsJson",
                table: "SharedSpaces",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SyncCovers",
                table: "SharedSpaces",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "HasLocalCover",
                table: "SharedSpaceBooks",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RelayUrlsJson",
                table: "SharedSpaces");

            migrationBuilder.DropColumn(
                name: "SyncCovers",
                table: "SharedSpaces");

            migrationBuilder.DropColumn(
                name: "HasLocalCover",
                table: "SharedSpaceBooks");
        }
    }
}
