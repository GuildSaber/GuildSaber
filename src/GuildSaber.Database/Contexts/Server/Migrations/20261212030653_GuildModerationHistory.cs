using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GuildSaber.Database.Contexts.Server.Migrations;

/// <inheritdoc />
public partial class _20261212030653_GuildModerationHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GuildModerationEntries",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                ModeratorId = table.Column<int>(type: "integer", nullable: false),
                Action = table.Column<byte>(type: "smallint", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GuildModerationEntries", x => x.Id);
                table.ForeignKey(
                    name: "FK_GuildModerationEntries_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_GuildModerationEntries_Players_ModeratorId",
                    column: x => x.ModeratorId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_GuildModerationEntries_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_GuildModerationEntries_GuildId_CreatedAt_Id",
            table: "GuildModerationEntries",
            columns: new[] { "GuildId", "CreatedAt", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_GuildModerationEntries_ModeratorId",
            table: "GuildModerationEntries",
            column: "ModeratorId");

        migrationBuilder.CreateIndex(
            name: "IX_GuildModerationEntries_PlayerId",
            table: "GuildModerationEntries",
            column: "PlayerId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GuildModerationEntries");
    }
}
