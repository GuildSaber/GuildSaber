using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuildSaber.Database.Contexts.Server.Migrations;

/// <inheritdoc />
public partial class _20261226142523_QueuePendingMapRanks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PendingMapRanks",
            columns: table => new
            {
                RankedMapId = table.Column<long>(type: "bigint", nullable: false),
                QueuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PendingMapRanks", x => x.RankedMapId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PendingMapRanks_QueuedAt_RankedMapId",
            table: "PendingMapRanks",
            columns: new[] { "QueuedAt", "RankedMapId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PendingMapRanks");
    }
}
