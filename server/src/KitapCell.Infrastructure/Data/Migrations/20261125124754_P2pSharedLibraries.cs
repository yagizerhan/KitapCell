using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KitapCell.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class P2pSharedLibraries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SharedSpaces",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SpaceKey = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    TopicHash = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    SecretKeyProtected = table.Column<string>(type: "TEXT", nullable: false),
                    AdminPrivateKeyProtected = table.Column<string>(type: "TEXT", nullable: true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    MyPermissions = table.Column<int>(type: "INTEGER", nullable: false),
                    MyGrantToken = table.Column<string>(type: "TEXT", nullable: false),
                    KeepAllFilesOffline = table.Column<bool>(type: "INTEGER", nullable: false),
                    SyncMySocial = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastSyncedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedSpaces", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserP2pProfiles",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    PublicKey = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    PrivateKeyProtected = table.Column<string>(type: "TEXT", nullable: false),
                    Fingerprint = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Bio = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    ShareSocialByDefault = table.Column<bool>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserP2pProfiles", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_UserP2pProfiles_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SharedSpaceBooks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SharedSpaceId = table.Column<int>(type: "INTEGER", nullable: false),
                    BookUid = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Subtitle = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    Authors = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    Isbn = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    Description = table.Column<string>(type: "TEXT", nullable: true),
                    CategoryName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    SeriesName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    SeriesIndex = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    Language = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    PublishedYear = table.Column<int>(type: "INTEGER", nullable: true),
                    HasFile = table.Column<bool>(type: "INTEGER", nullable: false),
                    FileSha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    FileName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    FileFormat = table.Column<int>(type: "INTEGER", nullable: true),
                    FileSizeBytes = table.Column<long>(type: "INTEGER", nullable: true),
                    CoverSha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    LocalWorkId = table.Column<int>(type: "INTEGER", nullable: true),
                    LocalDigitalFileId = table.Column<int>(type: "INTEGER", nullable: true),
                    SourceNodeId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    SourcePeerName = table.Column<string>(type: "TEXT", maxLength: 160, nullable: true),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedSpaceBooks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SharedSpaceBooks_SharedSpaces_SharedSpaceId",
                        column: x => x.SharedSpaceId,
                        principalTable: "SharedSpaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SharedSpaceMembers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SharedSpaceId = table.Column<int>(type: "INTEGER", nullable: false),
                    UserPublicKey = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Fingerprint = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Bio = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    Permissions = table.Column<int>(type: "INTEGER", nullable: false),
                    LastSeenAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedSpaceMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SharedSpaceMembers_SharedSpaces_SharedSpaceId",
                        column: x => x.SharedSpaceId,
                        principalTable: "SharedSpaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SharedSpaceSocialEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SharedSpaceId = table.Column<int>(type: "INTEGER", nullable: false),
                    EntryUid = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    UserPublicKey = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    UserDisplayName = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    BookTitle = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    BookAuthors = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    BookIsbn = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    SharedBookUid = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    Rating = table.Column<int>(type: "INTEGER", nullable: true),
                    Review = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    HasSpoilers = table.Column<bool>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    Signature = table.Column<string>(type: "TEXT", maxLength: 400, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedSpaceSocialEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SharedSpaceSocialEntries_SharedSpaces_SharedSpaceId",
                        column: x => x.SharedSpaceId,
                        principalTable: "SharedSpaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SpaceInvites",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SharedSpaceId = table.Column<int>(type: "INTEGER", nullable: false),
                    Label = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    Permissions = table.Column<int>(type: "INTEGER", nullable: false),
                    Code = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    ExpiresAt = table.Column<long>(type: "INTEGER", nullable: true),
                    RevokedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpaceInvites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpaceInvites_SharedSpaces_SharedSpaceId",
                        column: x => x.SharedSpaceId,
                        principalTable: "SharedSpaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SpacePeers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SharedSpaceId = table.Column<int>(type: "INTEGER", nullable: false),
                    NodeId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 160, nullable: true),
                    EndpointUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    IsLan = table.Column<bool>(type: "INTEGER", nullable: false),
                    LastSeenAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastSyncAt = table.Column<long>(type: "INTEGER", nullable: true),
                    LastError = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    KnownBookCount = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpacePeers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpacePeers_SharedSpaces_SharedSpaceId",
                        column: x => x.SharedSpaceId,
                        principalTable: "SharedSpaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SharedSpaceBooks_SharedSpaceId_BookUid",
                table: "SharedSpaceBooks",
                columns: new[] { "SharedSpaceId", "BookUid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SharedSpaceBooks_SharedSpaceId_FileSha256",
                table: "SharedSpaceBooks",
                columns: new[] { "SharedSpaceId", "FileSha256" });

            migrationBuilder.CreateIndex(
                name: "IX_SharedSpaceMembers_SharedSpaceId_UserPublicKey",
                table: "SharedSpaceMembers",
                columns: new[] { "SharedSpaceId", "UserPublicKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SharedSpaces_SpaceKey",
                table: "SharedSpaces",
                column: "SpaceKey");

            migrationBuilder.CreateIndex(
                name: "IX_SharedSpaces_TopicHash",
                table: "SharedSpaces",
                column: "TopicHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SharedSpaceSocialEntries_SharedSpaceId_EntryUid",
                table: "SharedSpaceSocialEntries",
                columns: new[] { "SharedSpaceId", "EntryUid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SharedSpaceSocialEntries_SharedSpaceId_UpdatedAt",
                table: "SharedSpaceSocialEntries",
                columns: new[] { "SharedSpaceId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SpaceInvites_SharedSpaceId",
                table: "SpaceInvites",
                column: "SharedSpaceId");

            migrationBuilder.CreateIndex(
                name: "IX_SpacePeers_SharedSpaceId_EndpointUrl",
                table: "SpacePeers",
                columns: new[] { "SharedSpaceId", "EndpointUrl" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserP2pProfiles_PublicKey",
                table: "UserP2pProfiles",
                column: "PublicKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SharedSpaceBooks");

            migrationBuilder.DropTable(
                name: "SharedSpaceMembers");

            migrationBuilder.DropTable(
                name: "SharedSpaceSocialEntries");

            migrationBuilder.DropTable(
                name: "SpaceInvites");

            migrationBuilder.DropTable(
                name: "SpacePeers");

            migrationBuilder.DropTable(
                name: "UserP2pProfiles");

            migrationBuilder.DropTable(
                name: "SharedSpaces");
        }
    }
}
