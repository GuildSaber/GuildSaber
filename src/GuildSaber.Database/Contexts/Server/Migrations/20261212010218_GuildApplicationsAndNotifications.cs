using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GuildSaber.Database.Contexts.Server.Migrations;

/// <inheritdoc />
public partial class _20261212010218_GuildApplicationsAndNotifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GuildApplications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Introduction = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ReviewedById = table.Column<int>(type: "integer", nullable: true),
                Accepted = table.Column<bool>(type: "boolean", nullable: true),
                RefusalReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GuildApplications", x => x.Id);
                table.ForeignKey(
                    name: "FK_GuildApplications_Members_GuildId_PlayerId",
                    columns: x => new { x.GuildId, x.PlayerId },
                    principalTable: "Members",
                    principalColumns: new[] { "GuildId", "PlayerId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_GuildApplications_Players_ReviewedById",
                    column: x => x.ReviewedById,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        // Members with an outstanding request predate the application history.
        migrationBuilder.Sql("""
            INSERT INTO "GuildApplications" ("Id", "GuildId", "PlayerId", "SubmittedAt")
            SELECT gen_random_uuid(), "GuildId", "PlayerId", "CreatedAt"
            FROM "Members"
            WHERE "JoinState" = 2;
            """);

        migrationBuilder.CreateTable(
            name: "PlayerNotifications",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Kind = table.Column<byte>(type: "smallint", nullable: false),
                Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                Read = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PlayerNotifications", x => x.Id);
                table.ForeignKey(
                    name: "FK_PlayerNotifications_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PlayerNotifications_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_GuildApplications_GuildId_PlayerId",
            table: "GuildApplications",
            columns: new[] { "GuildId", "PlayerId" },
            unique: true,
            filter: "\"ReviewedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_GuildApplications_GuildId_SubmittedAt_Id",
            table: "GuildApplications",
            columns: new[] { "GuildId", "SubmittedAt", "Id" },
            filter: "\"ReviewedAt\" IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_GuildApplications_ReviewedById",
            table: "GuildApplications",
            column: "ReviewedById");

        migrationBuilder.CreateIndex(
            name: "IX_PlayerNotifications_GuildId",
            table: "PlayerNotifications",
            column: "GuildId");

        migrationBuilder.CreateIndex(
            name: "IX_PlayerNotifications_PlayerId_GuildId_Id",
            table: "PlayerNotifications",
            columns: new[] { "PlayerId", "GuildId", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_PlayerNotifications_PlayerId_Id",
            table: "PlayerNotifications",
            columns: new[] { "PlayerId", "Id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GuildApplications");

        migrationBuilder.DropTable(
            name: "PlayerNotifications");
    }
}
