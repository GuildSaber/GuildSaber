using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuildSaber.Database.Contexts.Server.Migrations;

/// <inheritdoc />
public partial class _20261226150351_ReserveMapRankUpdateSpace : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterTable(
            name: "RankedScores")
            .Annotation("Npgsql:StorageParameter:fillfactor", 50);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterTable(
            name: "RankedScores")
            .OldAnnotation("Npgsql:StorageParameter:fillfactor", 50);
    }
}
