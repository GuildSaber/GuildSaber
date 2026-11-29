using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuildSaber.Database.Contexts.DiscordBot.Migrations;

/// <inheritdoc />
public partial class _20261129034331_FlexEarnedAchievements : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int[]>(
            name: "EarnedAchievementIds",
            table: "FlexHistories",
            type: "integer[]",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "EarnedAchievementIds",
            table: "FlexHistories");
    }
}
