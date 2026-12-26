using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuildSaber.Database.Contexts.Server.Migrations;

/// <inheritdoc />
public partial class _20261226011830_IndexPlaysByPlayerAndDifficulty : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Scores_PlayerId",
            table: "Scores");

        migrationBuilder.CreateIndex(
            name: "IX_Scores_PlayerId_SongDifficultyId",
            table: "Scores",
            columns: new[] { "PlayerId", "SongDifficultyId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Scores_PlayerId_SongDifficultyId",
            table: "Scores");

        migrationBuilder.CreateIndex(
            name: "IX_Scores_PlayerId",
            table: "Scores",
            column: "PlayerId");
    }
}
