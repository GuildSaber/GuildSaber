using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuildSaber.Database.Contexts.Server.Migrations;

/// <inheritdoc />
public partial class _20261211225602_GuildContextSync : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The migrator seeds contexts 1 and 2 explicitly, without advancing the PostgreSQL identity.
        migrationBuilder.Sql("""
            SELECT setval(pg_get_serial_sequence('"Contexts"', 'Id'),
                GREATEST(2, (SELECT MAX("Id") FROM "Contexts"),
                    pg_sequence_last_value(pg_get_serial_sequence('"Contexts"', 'Id')::regclass)));
            """);

        migrationBuilder.DropIndex(
            name: "IX_MapRequestThreads_ContextId",
            table: "MapRequestThreads");

        migrationBuilder.AddColumn<long>(
            name: "SourceThreadId",
            table: "MapRequestThreads",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "SourceCategoryId",
            table: "Categories",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ContextSyncs",
            columns: table => new
            {
                GuildId = table.Column<int>(type: "integer", nullable: false),
                SourceContextId = table.Column<int>(type: "integer", nullable: false),
                TargetContextId = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContextSyncs", x => x.GuildId);
                table.CheckConstraint("CK_ContextSyncs_DistinctContexts", "\"SourceContextId\" <> \"TargetContextId\"");
                table.ForeignKey(
                    name: "FK_ContextSyncs_Contexts_GuildId_SourceContextId",
                    columns: x => new { x.GuildId, x.SourceContextId },
                    principalTable: "Contexts",
                    principalColumns: new[] { "GuildId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ContextSyncs_Contexts_GuildId_TargetContextId",
                    columns: x => new { x.GuildId, x.TargetContextId },
                    principalTable: "Contexts",
                    principalColumns: new[] { "GuildId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MapRequestThreads_ContextId_SourceThreadId",
            table: "MapRequestThreads",
            columns: new[] { "ContextId", "SourceThreadId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MapRequestThreads_SourceThreadId",
            table: "MapRequestThreads",
            column: "SourceThreadId");

        migrationBuilder.CreateIndex(
            name: "IX_Categories_ContextId_SourceCategoryId",
            table: "Categories",
            columns: new[] { "ContextId", "SourceCategoryId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Categories_SourceCategoryId",
            table: "Categories",
            column: "SourceCategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_ContextSyncs_GuildId_SourceContextId",
            table: "ContextSyncs",
            columns: new[] { "GuildId", "SourceContextId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContextSyncs_GuildId_TargetContextId",
            table: "ContextSyncs",
            columns: new[] { "GuildId", "TargetContextId" });

        migrationBuilder.AddForeignKey(
            name: "FK_Categories_Categories_SourceCategoryId",
            table: "Categories",
            column: "SourceCategoryId",
            principalTable: "Categories",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_MapRequestThreads_MapRequestThreads_SourceThreadId",
            table: "MapRequestThreads",
            column: "SourceThreadId",
            principalTable: "MapRequestThreads",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Categories_Categories_SourceCategoryId",
            table: "Categories");

        migrationBuilder.DropForeignKey(
            name: "FK_MapRequestThreads_MapRequestThreads_SourceThreadId",
            table: "MapRequestThreads");

        migrationBuilder.DropTable(
            name: "ContextSyncs");

        migrationBuilder.DropIndex(
            name: "IX_MapRequestThreads_ContextId_SourceThreadId",
            table: "MapRequestThreads");

        migrationBuilder.DropIndex(
            name: "IX_MapRequestThreads_SourceThreadId",
            table: "MapRequestThreads");

        migrationBuilder.DropIndex(
            name: "IX_Categories_ContextId_SourceCategoryId",
            table: "Categories");

        migrationBuilder.DropIndex(
            name: "IX_Categories_SourceCategoryId",
            table: "Categories");

        migrationBuilder.DropColumn(
            name: "SourceThreadId",
            table: "MapRequestThreads");

        migrationBuilder.DropColumn(
            name: "SourceCategoryId",
            table: "Categories");

        migrationBuilder.CreateIndex(
            name: "IX_MapRequestThreads_ContextId",
            table: "MapRequestThreads",
            column: "ContextId");
    }
}
