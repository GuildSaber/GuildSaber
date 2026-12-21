using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using NpgsqlTypes;

#nullable disable

namespace GuildSaber.Database.Contexts.Server.Migrations;

/// <inheritdoc />
public partial class _20261221161948_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ConsumedCubeCommunityTickets",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                DiscordId = table.Column<decimal>(type: "numeric(20,0)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ConsumedCubeCommunityTickets", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Controllers",
            columns: table => new
            {
                Id = table.Column<short>(type: "smallint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                BeatLeaderControllerId = table.Column<int>(type: "integer", nullable: true),
                BeatLeaderKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                ScoreSaberKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Controllers", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "GameModes",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:IdentitySequenceOptions", "'9', '1', '', '', 'False', '1'")
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GameModes", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Guilds",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:IdentitySequenceOptions", "'3', '1', '', '', 'False', '1'")
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Status = table.Column<byte>(type: "smallint", nullable: false),
                DiscordInfo_ConfirmedScoreFeedChannelId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                DiscordInfo_DiscordInviteCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                DiscordInfo_MainDiscordGuildId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                DiscordInfo_RefusedScoreFeedChannelId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                Info_Color = table.Column<int>(type: "integer", nullable: false),
                Info_CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Info_Description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Info_Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                Info_SmallName = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                Requirements_AccountAgeUnix = table.Column<int>(type: "integer", nullable: true),
                Requirements_MaxPP = table.Column<int>(type: "integer", nullable: true),
                Requirements_MaxRank = table.Column<int>(type: "integer", nullable: true),
                Requirements_MinPP = table.Column<int>(type: "integer", nullable: true),
                Requirements_MinPlayCount = table.Column<int>(type: "integer", nullable: true),
                Requirements_MinRank = table.Column<int>(type: "integer", nullable: true),
                Requirements_RequireSubmission = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Guilds", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Hmds",
            columns: table => new
            {
                Id = table.Column<short>(type: "smallint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                BeatLeaderHmdId = table.Column<int>(type: "integer", nullable: true),
                BeatLeaderKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                ScoreSaberKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Hmds", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "PlayModes",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:IdentitySequenceOptions", "'4', '1', '', '', 'False', '1'")
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PlayModes", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Songs",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Hash = table.Column<string>(type: "character(40)", fixedLength: true, maxLength: 40, nullable: false),
                BeatSaverKey = table.Column<string>(type: "text", nullable: true),
                UploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Info_BeatSaverName = table.Column<string>(type: "text", nullable: false),
                Info_MapperName = table.Column<string>(type: "text", nullable: false),
                Info_SongAuthorName = table.Column<string>(type: "text", nullable: false),
                Info_SongName = table.Column<string>(type: "text", nullable: false),
                Info_SongSubName = table.Column<string>(type: "text", nullable: false),
                Stats_BPM = table.Column<float>(type: "real", nullable: false),
                Stats_DurationSec = table.Column<float>(type: "real", nullable: false),
                Stats_IsAutoMapped = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Songs", x => x.Id);
                table.UniqueConstraint("AK_Songs_Hash", x => x.Hash);
            });

        migrationBuilder.CreateTable(
            name: "Contexts",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:IdentitySequenceOptions", "'3', '1', '', '', 'False', '1'")
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                Type = table.Column<int>(type: "integer", nullable: false),
                Info_Description = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                Info_Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Contexts", x => x.Id);
                table.UniqueConstraint("AK_Contexts_GuildId_Id", x => new { x.GuildId, x.Id });
                table.ForeignKey(
                    name: "FK_Contexts_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Points",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:IdentitySequenceOptions", "'4', '1', '', '', 'False', '1'")
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                CurveSettings_Accuracy = table.Column<NpgsqlPoint[]>(type: "point[]", nullable: false),
                CurveSettings_AccuracyBonusRatio = table.Column<double>(type: "double precision", nullable: false),
                CurveSettings_Difficulty = table.Column<NpgsqlPoint[]>(type: "point[]", nullable: false),
                CurveSettings_MapCurvePolicy = table.Column<byte>(type: "smallint", nullable: false),
                CurveSettings_RunnerUpRewardFractions = table.Column<double[]>(type: "double precision[]", nullable: false),
                Info_Description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Info_Name = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                ModifierValues_BatteryEnergy = table.Column<float>(type: "real", nullable: false),
                ModifierValues_DisappearingArrows = table.Column<float>(type: "real", nullable: false),
                ModifierValues_FasterSong = table.Column<float>(type: "real", nullable: false),
                ModifierValues_GhostNotes = table.Column<float>(type: "real", nullable: false),
                ModifierValues_InstaFail = table.Column<float>(type: "real", nullable: false),
                ModifierValues_NoArrows = table.Column<float>(type: "real", nullable: false),
                ModifierValues_NoBombs = table.Column<float>(type: "real", nullable: false),
                ModifierValues_NoFail = table.Column<float>(type: "real", nullable: false),
                ModifierValues_NoObstacles = table.Column<float>(type: "real", nullable: false),
                ModifierValues_OffPlatform = table.Column<float>(type: "real", nullable: false),
                ModifierValues_OldDots = table.Column<float>(type: "real", nullable: false),
                ModifierValues_ProMode = table.Column<float>(type: "real", nullable: false),
                ModifierValues_SlowerSong = table.Column<float>(type: "real", nullable: false),
                ModifierValues_SmallNotes = table.Column<float>(type: "real", nullable: false),
                ModifierValues_StrictAngles = table.Column<float>(type: "real", nullable: false),
                ModifierValues_SuperFastSong = table.Column<float>(type: "real", nullable: false),
                WeightingSettings_IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                WeightingSettings_Multiplier = table.Column<double>(type: "double precision", nullable: false),
                WeightingSettings_TopScoreCountToConsider = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Points", x => x.Id);
                table.ForeignKey(
                    name: "FK_Points_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Players",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                CubeCommunityId = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                Platform = table.Column<int>(type: "integer", nullable: false),
                HmdId = table.Column<short>(type: "smallint", nullable: true),
                IsManager = table.Column<bool>(type: "boolean", nullable: false),
                Info_AvatarUrl = table.Column<string>(type: "text", nullable: false),
                Info_Country = table.Column<string>(type: "text", nullable: false),
                Info_CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Info_Username = table.Column<string>(type: "text", nullable: false),
                LinkedAccounts_BeatLeaderId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                LinkedAccounts_BeatLeaderNativeId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                LinkedAccounts_DiscordId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                LinkedAccounts_MetaPCId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                LinkedAccounts_MetaPCIdSource = table.Column<byte>(type: "smallint", nullable: false),
                LinkedAccounts_ScoreSaberId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                LinkedAccounts_ScoreSaberNativeId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                LinkedAccounts_SteamId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                LinkedAccounts_SteamIdSource = table.Column<byte>(type: "smallint", nullable: false),
                SubscriptionInfo_Tier = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Players", x => x.Id);
                table.CheckConstraint("CK_Players_BeatLeaderId_Range", "\"LinkedAccounts_BeatLeaderId\"\n    BETWEEN 1 AND 99999999\nOR \"LinkedAccounts_BeatLeaderId\"\n    BETWEEN 100000000000000 AND 99999999999999999");
                table.CheckConstraint("CK_Players_BeatLeaderNativeId_Range", "\"LinkedAccounts_BeatLeaderNativeId\" BETWEEN 1 AND 99999999");
                table.CheckConstraint("CK_Players_MetaPCId_Range", "\"LinkedAccounts_MetaPCId\" BETWEEN 100000000000000 AND 69999999999999999");
                table.CheckConstraint("CK_Players_ScoreSaberId_Range", "\"LinkedAccounts_ScoreSaberId\"\n    BETWEEN 100000000000000 AND 99999999999999999\nOR \"LinkedAccounts_ScoreSaberId\"\n    BETWEEN 1000000000000000000 AND 9999999999999999999");
                table.CheckConstraint("CK_Players_ScoreSaberNativeId_Match", "\"LinkedAccounts_ScoreSaberId\"\n    NOT BETWEEN 1000000000000000000 AND 9999999999999999999\nOR \"LinkedAccounts_ScoreSaberNativeId\" IS NOT DISTINCT FROM \"LinkedAccounts_ScoreSaberId\"");
                table.CheckConstraint("CK_Players_ScoreSaberNativeId_Range", "\"LinkedAccounts_ScoreSaberNativeId\" BETWEEN 1000000000000000000 AND 9999999999999999999");
                table.CheckConstraint("CK_Players_SteamId_Range", "\"LinkedAccounts_SteamId\" BETWEEN 70000000000000000 AND 99999999999999999");
                table.ForeignKey(
                    name: "FK_Players_Hmds_HmdId",
                    column: x => x.HmdId,
                    principalTable: "Hmds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "SongDifficulties",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                BLLeaderboardId = table.Column<string>(type: "text", nullable: true),
                SSLeaderboardId = table.Column<int>(type: "integer", nullable: true),
                GameModeId = table.Column<int>(type: "integer", nullable: false),
                SongId = table.Column<int>(type: "integer", nullable: false),
                Difficulty = table.Column<int>(type: "integer", nullable: false),
                Stats_BombCount = table.Column<int>(type: "integer", nullable: false),
                Stats_Duration = table.Column<double>(type: "double precision", nullable: false),
                Stats_MaxScore = table.Column<int>(type: "integer", nullable: false),
                Stats_NoteCount = table.Column<int>(type: "integer", nullable: false),
                Stats_NoteJumpSpeed = table.Column<float>(type: "real", nullable: false),
                Stats_NotesPerSecond = table.Column<float>(type: "real", nullable: false),
                Stats_ObstacleCount = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SongDifficulties", x => x.Id);
                table.ForeignKey(
                    name: "FK_SongDifficulties_GameModes_GameModeId",
                    column: x => x.GameModeId,
                    principalTable: "GameModes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_SongDifficulties_Songs_SongId",
                    column: x => x.SongId,
                    principalTable: "Songs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AchievementLines",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                LegacyCategoryId = table.Column<int>(type: "integer", nullable: true),
                SyncLegacyCheckpoints = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AchievementLines", x => x.Id);
                table.UniqueConstraint("AK_AchievementLines_ContextId_Id", x => new { x.ContextId, x.Id });
                table.ForeignKey(
                    name: "FK_AchievementLines_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Categories",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                SourceCategoryId = table.Column<int>(type: "integer", nullable: true),
                LegacyCategoryId = table.Column<int>(type: "integer", nullable: true),
                Info_Description = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Info_Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Categories", x => x.Id);
                table.UniqueConstraint("AK_Categories_ContextId_Id", x => new { x.ContextId, x.Id });
                table.ForeignKey(
                    name: "FK_Categories_Categories_SourceCategoryId",
                    column: x => x.SourceCategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Categories_Contexts_GuildId_ContextId",
                    columns: x => new { x.GuildId, x.ContextId },
                    principalTable: "Contexts",
                    principalColumns: new[] { "GuildId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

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

        migrationBuilder.CreateTable(
            name: "LegacyAchievementLineImports",
            columns: table => new
            {
                ContextId = table.Column<int>(type: "integer", nullable: false),
                LegacyCategoryId = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LegacyAchievementLineImports", x => new { x.ContextId, x.LegacyCategoryId });
                table.ForeignKey(
                    name: "FK_LegacyAchievementLineImports_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ContextPoint",
            columns: table => new
            {
                ContextId = table.Column<int>(type: "integer", nullable: false),
                PointsId = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContextPoint", x => new { x.ContextId, x.PointsId });
                table.ForeignKey(
                    name: "FK_ContextPoint_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ContextPoint_Points_PointsId",
                    column: x => x.PointsId,
                    principalTable: "Points",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Boosts",
            columns: table => new
            {
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                Type = table.Column<int>(type: "integer", nullable: false),
                AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Boosts", x => new { x.GuildId, x.PlayerId });
                table.ForeignKey(
                    name: "FK_Boosts_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Boosts_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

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

        migrationBuilder.CreateTable(
            name: "MapRequestThreads",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                SourceThreadId = table.Column<long>(type: "bigint", nullable: true),
                AuthorId = table.Column<int>(type: "integer", nullable: true),
                IsLegacyImport = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MapRequestThreads", x => x.Id);
                table.ForeignKey(
                    name: "FK_MapRequestThreads_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MapRequestThreads_MapRequestThreads_SourceThreadId",
                    column: x => x.SourceThreadId,
                    principalTable: "MapRequestThreads",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_MapRequestThreads_Players_AuthorId",
                    column: x => x.AuthorId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "Members",
            columns: table => new
            {
                GuildId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                EditedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Permissions = table.Column<int>(type: "integer", nullable: false),
                JoinState = table.Column<int>(type: "integer", nullable: false),
                Priority = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Members", x => new { x.GuildId, x.PlayerId });
                table.ForeignKey(
                    name: "FK_Members_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Members_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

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

        migrationBuilder.CreateTable(
            name: "Sessions",
            columns: table => new
            {
                SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Browser = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                BrowserVersion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Platform = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                IsValid = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Sessions", x => x.SessionId);
                table.ForeignKey(
                    name: "FK_Sessions_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Scores",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                SongDifficultyId = table.Column<long>(type: "bigint", nullable: false),
                BaseScore = table.Column<int>(type: "integer", nullable: false),
                Modifiers = table.Column<int>(type: "integer", nullable: false),
                SetAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                MaxCombo = table.Column<int>(type: "integer", nullable: true),
                IsFullCombo = table.Column<bool>(type: "boolean", nullable: false),
                MissedNotes = table.Column<int>(type: "integer", nullable: false),
                BadCuts = table.Column<int>(type: "integer", nullable: false),
                HmdId = table.Column<short>(type: "smallint", nullable: true),
                LeftControllerId = table.Column<short>(type: "smallint", nullable: true),
                RightControllerId = table.Column<short>(type: "smallint", nullable: true),
                Type = table.Column<byte>(type: "smallint", nullable: false),
                Statistics_Exists = table.Column<bool>(type: "boolean", nullable: true),
                AccuracyTracker_AccLeft = table.Column<float>(type: "real", nullable: true),
                AccuracyTracker_AccRight = table.Column<float>(type: "real", nullable: true),
                AccuracyTracker_AccuracyGrid = table.Column<float[]>(type: "real[]", nullable: true),
                AccuracyTracker_LeftAverageCutGraphGrid = table.Column<float[]>(type: "real[]", nullable: true),
                AccuracyTracker_LeftPostSwing = table.Column<float>(type: "real", nullable: true),
                AccuracyTracker_LeftPreSwing = table.Column<float>(type: "real", nullable: true),
                AccuracyTracker_LeftTimeDependence = table.Column<float>(type: "real", nullable: true),
                AccuracyTracker_RightAverageCutGraphGrid = table.Column<float[]>(type: "real[]", nullable: true),
                AccuracyTracker_RightPostSwing = table.Column<float>(type: "real", nullable: true),
                AccuracyTracker_RightPreSwing = table.Column<float>(type: "real", nullable: true),
                AccuracyTracker_RightTimeDependence = table.Column<float>(type: "real", nullable: true),
                HitTracker_LeftBadCuts = table.Column<int>(type: "integer", nullable: true),
                HitTracker_LeftBombs = table.Column<int>(type: "integer", nullable: true),
                HitTracker_LeftMiss = table.Column<int>(type: "integer", nullable: true),
                HitTracker_LeftTiming = table.Column<float>(type: "real", nullable: true),
                HitTracker_Max115Streak = table.Column<int>(type: "integer", nullable: true),
                HitTracker_RightBadCuts = table.Column<int>(type: "integer", nullable: true),
                HitTracker_RightBombs = table.Column<int>(type: "integer", nullable: true),
                HitTracker_RightMiss = table.Column<int>(type: "integer", nullable: true),
                HitTracker_RightTiming = table.Column<float>(type: "real", nullable: true),
                ScoreGraphTracker_Graph = table.Column<List<float>>(type: "real[]", nullable: true),
                WinTracker_AverageHeight = table.Column<float>(type: "real", nullable: true),
                WinTracker_EndTime = table.Column<float>(type: "real", nullable: true),
                WinTracker_IsWin = table.Column<bool>(type: "boolean", nullable: true),
                WinTracker_JumpDistance = table.Column<float>(type: "real", nullable: true),
                WinTracker_MaxScore = table.Column<int>(type: "integer", nullable: true),
                WinTracker_TotalScore = table.Column<int>(type: "integer", nullable: true),
                AverageHeadPosition_X = table.Column<float>(type: "real", nullable: true),
                AverageHeadPosition_Y = table.Column<float>(type: "real", nullable: true),
                AverageHeadPosition_Z = table.Column<float>(type: "real", nullable: true),
                Statistics_WinTracker_PauseStatistics_Exists = table.Column<bool>(type: "boolean", nullable: true),
                PauseStatistics_PauseCount = table.Column<int>(type: "integer", nullable: true),
                PauseStatistics_TotalPauseDuration = table.Column<float>(type: "real", nullable: true),
                BeatLeaderScoreId = table.Column<int>(type: "integer", nullable: true),
                StatisticsRetry = table.Column<byte>(type: "smallint", nullable: true),
                ScoreSaberScoreId = table.Column<int>(type: "integer", nullable: true),
                HasReplay = table.Column<bool>(type: "boolean", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Scores", x => x.Id);
                table.ForeignKey(
                    name: "FK_Scores_Controllers_LeftControllerId",
                    column: x => x.LeftControllerId,
                    principalTable: "Controllers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Scores_Controllers_RightControllerId",
                    column: x => x.RightControllerId,
                    principalTable: "Controllers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Scores_Hmds_HmdId",
                    column: x => x.HmdId,
                    principalTable: "Hmds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Scores_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Scores_SongDifficulties_SongDifficultyId",
                    column: x => x.SongDifficultyId,
                    principalTable: "SongDifficulties",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ContextMainAchievementLines",
            columns: table => new
            {
                ContextId = table.Column<int>(type: "integer", nullable: false),
                LineId = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContextMainAchievementLines", x => x.ContextId);
                table.ForeignKey(
                    name: "FK_ContextMainAchievementLines_AchievementLines_ContextId_Line~",
                    columns: x => new { x.ContextId, x.LineId },
                    principalTable: "AchievementLines",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ContextMainAchievementLines_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Achievements",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                HideUntilEarned = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                ExcludeFromRankedMaps = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                CompletionXp = table.Column<float>(type: "real", nullable: false),
                CompletionXpCategoryId = table.Column<int>(type: "integer", nullable: true),
                type = table.Column<byte>(type: "smallint", nullable: false),
                DiscordBindings_RoleId = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                Info_Color = table.Column<int>(type: "integer", nullable: false),
                Info_Name = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                RequiredPassCount = table.Column<long>(type: "bigint", nullable: true),
                PerPassXp = table.Column<float>(type: "real", nullable: true),
                CategoryMatch = table.Column<byte>(type: "smallint", nullable: true),
                MinStar = table.Column<float>(type: "real", nullable: true),
                MaxStar = table.Column<float>(type: "real", nullable: true),
                LegacyLevelId = table.Column<int>(type: "integer", nullable: true),
                LegacyCategoryId = table.Column<int>(type: "integer", nullable: true),
                SyncLegacyPrerequisite = table.Column<bool>(type: "boolean", nullable: true),
                SyncLegacyDefinition = table.Column<bool>(type: "boolean", nullable: true),
                RequiredXp = table.Column<float>(type: "real", nullable: true),
                RequiredXpCategoryId = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Achievements", x => x.Id);
                table.UniqueConstraint("AK_Achievements_ContextId_Id", x => new { x.ContextId, x.Id });
                table.CheckConstraint("CK_Achievements_CompletionXp_Range", "\"CompletionXp\" BETWEEN 0 AND 3.4028235E+38");
                table.CheckConstraint("CK_Achievements_PassRule", "CASE\n    WHEN \"type\" IN (0, 1, 2) THEN\n        \"RequiredPassCount\" IS NOT NULL AND \"RequiredPassCount\" BETWEEN 0 AND 4294967295\n        AND \"CategoryMatch\" IS NOT NULL\n        AND \"CategoryMatch\" IN (\n            1, 2,\n            3, 4,\n            5\n        )\n        AND (\"MinStar\" IS NOT NULL) = (\"type\" <> 2)\n        AND (\"MaxStar\" IS NULL OR \"MinStar\" IS NOT NULL)\n    ELSE\n        \"type\" IN (3, 4)\n        AND \"CategoryMatch\" IS NULL AND \"RequiredPassCount\" IS NULL\n        AND \"PerPassXp\" IS NULL AND \"MinStar\" IS NULL AND \"MaxStar\" IS NULL\nEND");
                table.CheckConstraint("CK_Achievements_PerPassXp_Range", "\"PerPassXp\" BETWEEN 0 AND 3.4028235E+38");
                table.CheckConstraint("CK_Achievements_RequiredXp_Range", "\"RequiredXp\" BETWEEN 0 AND 3.4028235E+38");
                table.CheckConstraint("CK_Achievements_RequiredXp_Type", "(\"type\" = 3) = (\"RequiredXp\" IS NOT NULL)\nAND (\"RequiredXpCategoryId\" IS NULL OR \"RequiredXp\" IS NOT NULL)");
                table.CheckConstraint("CK_Achievements_StarRange", "\"MaxStar\" IS NULL OR \"MinStar\" < \"MaxStar\"");
                table.ForeignKey(
                    name: "FK_Achievements_CompletionXpCategory",
                    columns: x => new { x.ContextId, x.CompletionXpCategoryId },
                    principalTable: "Categories",
                    principalColumns: new[] { "ContextId", "Id" });
                table.ForeignKey(
                    name: "FK_Achievements_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Achievements_RequiredXpCategory",
                    columns: x => new { x.ContextId, x.RequiredXpCategoryId },
                    principalTable: "Categories",
                    principalColumns: new[] { "ContextId", "Id" });
            });

        migrationBuilder.CreateTable(
            name: "MapProposals",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ThreadId = table.Column<long>(type: "bigint", nullable: false),
                AuthorId = table.Column<int>(type: "integer", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                status = table.Column<byte>(type: "smallint", nullable: false),
                SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                AcceptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                AcceptedById = table.Column<int>(type: "integer", nullable: true),
                ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ClosedById = table.Column<int>(type: "integer", nullable: true),
                Reason = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MapProposals", x => x.Id);
                table.CheckConstraint("CK_MapProposals_Lifecycle", "(\"status\" = 0\n    AND \"SubmittedAt\" IS NULL AND \"AcceptedAt\" IS NULL AND \"ClosedAt\" IS NULL)\nOR (\"status\" = 1\n    AND \"SubmittedAt\" IS NOT NULL AND \"AcceptedAt\" IS NULL AND \"ClosedAt\" IS NULL)\nOR (\"status\" = 2\n    AND \"SubmittedAt\" IS NOT NULL AND \"AcceptedAt\" IS NOT NULL AND \"ClosedAt\" IS NULL)\nOR (\"status\" = 3\n    AND \"AcceptedAt\" IS NULL AND \"ClosedAt\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_MapProposals_MapRequestThreads_ThreadId",
                    column: x => x.ThreadId,
                    principalTable: "MapRequestThreads",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MapProposals_Players_AcceptedById",
                    column: x => x.AcceptedById,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_MapProposals_Players_AuthorId",
                    column: x => x.AuthorId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_MapProposals_Players_ClosedById",
                    column: x => x.ClosedById,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "MapRequestThreadBoosts",
            columns: table => new
            {
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                ThreadId = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MapRequestThreadBoosts", x => new { x.PlayerId, x.ThreadId });
                table.ForeignKey(
                    name: "FK_MapRequestThreadBoosts_MapRequestThreads_ThreadId",
                    column: x => x.ThreadId,
                    principalTable: "MapRequestThreads",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MapRequestThreadBoosts_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RankedMaps",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                ThreadId = table.Column<long>(type: "bigint", nullable: false),
                Info_CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Info_EditedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Rating_AccStar = table.Column<float>(type: "real", nullable: false),
                Rating_DiffStar = table.Column<float>(type: "real", nullable: false),
                Requirements_MandatoryModifiers = table.Column<int>(type: "integer", nullable: false),
                Requirements_MaxPauseDurationSec = table.Column<float>(type: "real", nullable: true),
                Requirements_MinAccuracy = table.Column<double>(type: "double precision", nullable: true),
                Requirements_NeedConfirmation = table.Column<bool>(type: "boolean", nullable: false),
                Requirements_NeedFullCombo = table.Column<bool>(type: "boolean", nullable: false),
                Requirements_ProhibitedModifiers = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RankedMaps", x => x.Id);
                table.UniqueConstraint("AK_RankedMaps_ContextId_Id", x => new { x.ContextId, x.Id });
                table.ForeignKey(
                    name: "FK_RankedMaps_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedMaps_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedMaps_MapRequestThreads_ThreadId",
                    column: x => x.ThreadId,
                    principalTable: "MapRequestThreads",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "ContextMembers",
            columns: table => new
            {
                GuildId = table.Column<int>(type: "integer", nullable: false),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                Xp = table.Column<float>(type: "real", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContextMembers", x => new { x.GuildId, x.ContextId, x.PlayerId });
                table.ForeignKey(
                    name: "FK_ContextMembers_Contexts_GuildId_ContextId",
                    columns: x => new { x.GuildId, x.ContextId },
                    principalTable: "Contexts",
                    principalColumns: new[] { "GuildId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ContextMembers_Members_GuildId_PlayerId",
                    columns: x => new { x.GuildId, x.PlayerId },
                    principalTable: "Members",
                    principalColumns: new[] { "GuildId", "PlayerId" },
                    onDelete: ReferentialAction.Cascade);
            });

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

        migrationBuilder.CreateTable(
            name: "GuildScoreVerdicts",
            columns: table => new
            {
                GuildId = table.Column<int>(type: "integer", nullable: false),
                ScoreId = table.Column<int>(type: "integer", nullable: false),
                Decision = table.Column<byte>(type: "smallint", nullable: false),
                DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GuildScoreVerdicts", x => new { x.GuildId, x.ScoreId });
                table.CheckConstraint("CK_GuildScoreVerdicts_Decision", "\"Decision\" IN (1, 2)");
                table.ForeignKey(
                    name: "FK_GuildScoreVerdicts_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_GuildScoreVerdicts_Scores_ScoreId",
                    column: x => x.ScoreId,
                    principalTable: "Scores",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AchievementLineCheckpoints",
            columns: table => new
            {
                ContextId = table.Column<int>(type: "integer", nullable: false),
                LineId = table.Column<int>(type: "integer", nullable: false),
                AchievementId = table.Column<int>(type: "integer", nullable: false),
                Position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AchievementLineCheckpoints", x => new { x.ContextId, x.LineId, x.AchievementId });
                table.CheckConstraint("CK_AchievementLineCheckpoints_Position", "\"Position\" >= 0");
                table.ForeignKey(
                    name: "FK_AchievementLineCheckpoints_Achievement",
                    columns: x => new { x.ContextId, x.AchievementId },
                    principalTable: "Achievements",
                    principalColumns: new[] { "ContextId", "Id" });
                table.ForeignKey(
                    name: "FK_AchievementLineCheckpoints_AchievementLines_ContextId_LineId",
                    columns: x => new { x.ContextId, x.LineId },
                    principalTable: "AchievementLines",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AchievementPoolCategories",
            columns: table => new
            {
                ContextId = table.Column<int>(type: "integer", nullable: false),
                AchievementId = table.Column<int>(type: "integer", nullable: false),
                CategoryId = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AchievementPoolCategories", x => new { x.ContextId, x.AchievementId, x.CategoryId });
                table.ForeignKey(
                    name: "FK_AchievementPoolCategories_Achievements_ContextId_Achievemen~",
                    columns: x => new { x.ContextId, x.AchievementId },
                    principalTable: "Achievements",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AchievementPoolCategories_Category",
                    columns: x => new { x.ContextId, x.CategoryId },
                    principalTable: "Categories",
                    principalColumns: new[] { "ContextId", "Id" });
            });

        migrationBuilder.CreateTable(
            name: "AchievementPrerequisiteGroups",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                AchievementId = table.Column<int>(type: "integer", nullable: false),
                RequiredCount = table.Column<int>(type: "integer", nullable: false),
                IsLegacyImport = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AchievementPrerequisiteGroups", x => x.Id);
                table.UniqueConstraint("AK_AchievementPrerequisiteGroups_ContextId_Id", x => new { x.ContextId, x.Id });
                table.CheckConstraint("CK_AchievementPrerequisiteGroups_RequiredCount", "\"RequiredCount\" > 0");
                table.ForeignKey(
                    name: "FK_AchievementPrerequisiteGroups_Achievements_ContextId_Achiev~",
                    columns: x => new { x.ContextId, x.AchievementId },
                    principalTable: "Achievements",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ContextProfileItems",
            columns: table => new
            {
                ContextId = table.Column<int>(type: "integer", nullable: false),
                Position = table.Column<int>(type: "integer", nullable: false),
                AchievementId = table.Column<int>(type: "integer", nullable: true),
                LineId = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ContextProfileItems", x => new { x.ContextId, x.Position });
                table.CheckConstraint("CK_ContextProfileItems_Position", "\"Position\" >= 0");
                table.CheckConstraint("CK_ContextProfileItems_Target", "(\"AchievementId\" IS NULL) <> (\"LineId\" IS NULL)");
                table.ForeignKey(
                    name: "FK_ContextProfileItems_Achievement",
                    columns: x => new { x.ContextId, x.AchievementId },
                    principalTable: "Achievements",
                    principalColumns: new[] { "ContextId", "Id" });
                table.ForeignKey(
                    name: "FK_ContextProfileItems_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ContextProfileItems_Line",
                    columns: x => new { x.ContextId, x.LineId },
                    principalTable: "AchievementLines",
                    principalColumns: new[] { "ContextId", "Id" });
            });

        migrationBuilder.CreateTable(
            name: "MapProposalChanges",
            columns: table => new
            {
                ProposalId = table.Column<long>(type: "bigint", nullable: false),
                Kind = table.Column<byte>(type: "smallint", nullable: false),
                Rating_AccStar = table.Column<float>(type: "real", nullable: true),
                Rating_DiffStar = table.Column<float>(type: "real", nullable: true),
                Rating_IsAccStarAutoCalculated = table.Column<bool>(type: "boolean", nullable: true),
                Rating_IsDiffStarAutoCalculated = table.Column<bool>(type: "boolean", nullable: true),
                Requirements_MandatoryModifiers = table.Column<int>(type: "integer", nullable: true),
                Requirements_MaxPauseDurationSec = table.Column<float>(type: "real", nullable: true),
                Requirements_MinAccuracy = table.Column<double>(type: "double precision", nullable: true),
                Requirements_NeedConfirmation = table.Column<bool>(type: "boolean", nullable: true),
                Requirements_NeedFullCombo = table.Column<bool>(type: "boolean", nullable: true),
                Requirements_ProhibitedModifiers = table.Column<int>(type: "integer", nullable: true),
                TargetAcceptedProposalId = table.Column<long>(type: "bigint", nullable: true),
                Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MapProposalChanges", x => x.ProposalId);
                table.ForeignKey(
                    name: "FK_MapProposalChanges_MapProposals_ProposalId",
                    column: x => x.ProposalId,
                    principalTable: "MapProposals",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MapProposalChanges_MapProposals_TargetAcceptedProposalId",
                    column: x => x.TargetAcceptedProposalId,
                    principalTable: "MapProposals",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "MapProposalVotes",
            columns: table => new
            {
                ProposalId = table.Column<long>(type: "bigint", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                Kind = table.Column<byte>(type: "smallint", nullable: false),
                IsPositive = table.Column<bool>(type: "boolean", nullable: false),
                VotedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Reason = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MapProposalVotes", x => new { x.ProposalId, x.PlayerId, x.Kind });
                table.CheckConstraint("CK_MapProposalVotes_Kind", "(\"Kind\" = 0 AND \"Reason\" IS NULL) OR \"Kind\" = 1");
                table.ForeignKey(
                    name: "FK_MapProposalVotes_MapProposals_ProposalId",
                    column: x => x.ProposalId,
                    principalTable: "MapProposals",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MapProposalVotes_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AchievementRankedMaps",
            columns: table => new
            {
                ContextId = table.Column<int>(type: "integer", nullable: false),
                AchievementId = table.Column<int>(type: "integer", nullable: false),
                RankedMapId = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AchievementRankedMaps", x => new { x.ContextId, x.AchievementId, x.RankedMapId });
                table.ForeignKey(
                    name: "FK_AchievementRankedMaps_Achievements_ContextId_AchievementId",
                    columns: x => new { x.ContextId, x.AchievementId },
                    principalTable: "Achievements",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AchievementRankedMaps_RankedMaps_ContextId_RankedMapId",
                    columns: x => new { x.ContextId, x.RankedMapId },
                    principalTable: "RankedMaps",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MapVersions",
            columns: table => new
            {
                RankedMapId = table.Column<long>(type: "bigint", nullable: false),
                SongDifficultyId = table.Column<long>(type: "bigint", nullable: false),
                PlayModeId = table.Column<int>(type: "integer", nullable: false),
                SongId = table.Column<int>(type: "integer", nullable: false),
                AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Order = table.Column<byte>(type: "smallint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MapVersions", x => new { x.RankedMapId, x.SongDifficultyId, x.PlayModeId });
                table.ForeignKey(
                    name: "FK_MapVersions_PlayModes_PlayModeId",
                    column: x => x.PlayModeId,
                    principalTable: "PlayModes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MapVersions_RankedMaps_RankedMapId",
                    column: x => x.RankedMapId,
                    principalTable: "RankedMaps",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MapVersions_SongDifficulties_SongDifficultyId",
                    column: x => x.SongDifficultyId,
                    principalTable: "SongDifficulties",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MapVersions_Songs_SongId",
                    column: x => x.SongId,
                    principalTable: "Songs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RankedMapCategories",
            columns: table => new
            {
                ContextId = table.Column<int>(type: "integer", nullable: false),
                RankedMapId = table.Column<long>(type: "bigint", nullable: false),
                CategoryId = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RankedMapCategories", x => new { x.ContextId, x.RankedMapId, x.CategoryId });
                table.ForeignKey(
                    name: "FK_RankedMapCategories_Categories_ContextId_CategoryId",
                    columns: x => new { x.ContextId, x.CategoryId },
                    principalTable: "Categories",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedMapCategories_RankedMaps_ContextId_RankedMapId",
                    columns: x => new { x.ContextId, x.RankedMapId },
                    principalTable: "RankedMaps",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RankedMapPointCurves",
            columns: table => new
            {
                RankedMapId = table.Column<long>(type: "bigint", nullable: false),
                PointId = table.Column<int>(type: "integer", nullable: false),
                Curve = table.Column<NpgsqlPoint[]>(type: "point[]", nullable: false),
                BenchmarkAccuracies = table.Column<double[]>(type: "double precision[]", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RankedMapPointCurves", x => new { x.RankedMapId, x.PointId });
                table.ForeignKey(
                    name: "FK_RankedMapPointCurves_Points_PointId",
                    column: x => x.PointId,
                    principalTable: "Points",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedMapPointCurves_RankedMaps_RankedMapId",
                    column: x => x.RankedMapId,
                    principalTable: "RankedMaps",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RankedScores",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                RankedMapId = table.Column<long>(type: "bigint", nullable: false),
                SongDifficultyId = table.Column<long>(type: "bigint", nullable: false),
                PointId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                ScoreId = table.Column<int>(type: "integer", nullable: false),
                PrevScoreId = table.Column<int>(type: "integer", nullable: true),
                IsSelected = table.Column<bool>(type: "boolean", nullable: false),
                EffectiveScore = table.Column<int>(type: "integer", nullable: false),
                EditedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Type = table.Column<byte>(type: "smallint", nullable: false),
                InvalidReason = table.Column<int>(type: "integer", nullable: true),
                RawPoints = table.Column<float>(type: "real", nullable: true),
                Rank = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RankedScores", x => x.Id);
                table.ForeignKey(
                    name: "FK_RankedScores_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedScores_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedScores_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedScores_Points_PointId",
                    column: x => x.PointId,
                    principalTable: "Points",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedScores_RankedMaps_RankedMapId",
                    column: x => x.RankedMapId,
                    principalTable: "RankedMaps",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedScores_Scores_PrevScoreId",
                    column: x => x.PrevScoreId,
                    principalTable: "Scores",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedScores_Scores_ScoreId",
                    column: x => x.ScoreId,
                    principalTable: "Scores",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RankedScores_SongDifficulties_SongDifficultyId",
                    column: x => x.SongDifficultyId,
                    principalTable: "SongDifficulties",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MemberAchievementProfiles",
            columns: table => new
            {
                GuildId = table.Column<int>(type: "integer", nullable: false),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberAchievementProfiles", x => new { x.GuildId, x.ContextId, x.PlayerId });
                table.ForeignKey(
                    name: "FK_MemberAchievementProfiles_ContextMembers_GuildId_ContextId_~",
                    columns: x => new { x.GuildId, x.ContextId, x.PlayerId },
                    principalTable: "ContextMembers",
                    principalColumns: new[] { "GuildId", "ContextId", "PlayerId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MemberAchievementStats",
            columns: table => new
            {
                GuildId = table.Column<int>(type: "integer", nullable: false),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                AchievementId = table.Column<int>(type: "integer", nullable: false),
                IsEarned = table.Column<bool>(type: "boolean", nullable: false),
                PassCount = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberAchievementStats", x => new { x.GuildId, x.ContextId, x.PlayerId, x.AchievementId });
                table.CheckConstraint("CK_MemberAchievementStats_HasProgress", "\"IsEarned\" OR \"PassCount\" IS NOT NULL");
                table.CheckConstraint("CK_MemberAchievementStats_PassCount", "\"PassCount\" > 0");
                table.ForeignKey(
                    name: "FK_MemberAchievementStats_Achievements_ContextId_AchievementId",
                    columns: x => new { x.ContextId, x.AchievementId },
                    principalTable: "Achievements",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberAchievementStats_ContextMembers_GuildId_ContextId_Pla~",
                    columns: x => new { x.GuildId, x.ContextId, x.PlayerId },
                    principalTable: "ContextMembers",
                    principalColumns: new[] { "GuildId", "ContextId", "PlayerId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MemberCategoryXp",
            columns: table => new
            {
                GuildId = table.Column<int>(type: "integer", nullable: false),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                CategoryId = table.Column<int>(type: "integer", nullable: false),
                Xp = table.Column<float>(type: "real", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberCategoryXp", x => new { x.GuildId, x.ContextId, x.PlayerId, x.CategoryId });
                table.ForeignKey(
                    name: "FK_MemberCategoryXp_Categories_ContextId_CategoryId",
                    columns: x => new { x.ContextId, x.CategoryId },
                    principalTable: "Categories",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberCategoryXp_ContextMembers_GuildId_ContextId_PlayerId",
                    columns: x => new { x.GuildId, x.ContextId, x.PlayerId },
                    principalTable: "ContextMembers",
                    principalColumns: new[] { "GuildId", "ContextId", "PlayerId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MemberPointStats",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                GuildId = table.Column<int>(type: "integer", nullable: false),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                PointId = table.Column<int>(type: "integer", nullable: false),
                CategoryId = table.Column<int>(type: "integer", nullable: true),
                Points = table.Column<float>(type: "real", nullable: false),
                PassCount = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberPointStats", x => x.Id);
                table.ForeignKey(
                    name: "FK_MemberPointStats_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberPointStats_ContextMembers_GuildId_ContextId_PlayerId",
                    columns: x => new { x.GuildId, x.ContextId, x.PlayerId },
                    principalTable: "ContextMembers",
                    principalColumns: new[] { "GuildId", "ContextId", "PlayerId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberPointStats_Contexts_ContextId",
                    column: x => x.ContextId,
                    principalTable: "Contexts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberPointStats_Guilds_GuildId",
                    column: x => x.GuildId,
                    principalTable: "Guilds",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberPointStats_Players_PlayerId",
                    column: x => x.PlayerId,
                    principalTable: "Players",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberPointStats_Points_PointId",
                    column: x => x.PointId,
                    principalTable: "Points",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MemberProfileItems",
            columns: table => new
            {
                GuildId = table.Column<int>(type: "integer", nullable: false),
                ContextId = table.Column<int>(type: "integer", nullable: false),
                PlayerId = table.Column<int>(type: "integer", nullable: false),
                Position = table.Column<int>(type: "integer", nullable: false),
                AchievementId = table.Column<int>(type: "integer", nullable: true),
                LineId = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberProfileItems", x => new { x.GuildId, x.ContextId, x.PlayerId, x.Position });
                table.CheckConstraint("CK_MemberProfileItems_Position", "\"Position\" >= 0");
                table.CheckConstraint("CK_MemberProfileItems_Target", "(\"AchievementId\" IS NULL) <> (\"LineId\" IS NULL)");
                table.ForeignKey(
                    name: "FK_MemberProfileItems_Achievement",
                    columns: x => new { x.ContextId, x.AchievementId },
                    principalTable: "Achievements",
                    principalColumns: new[] { "ContextId", "Id" });
                table.ForeignKey(
                    name: "FK_MemberProfileItems_ContextMembers_GuildId_ContextId_PlayerId",
                    columns: x => new { x.GuildId, x.ContextId, x.PlayerId },
                    principalTable: "ContextMembers",
                    principalColumns: new[] { "GuildId", "ContextId", "PlayerId" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MemberProfileItems_Line",
                    columns: x => new { x.ContextId, x.LineId },
                    principalTable: "AchievementLines",
                    principalColumns: new[] { "ContextId", "Id" });
            });

        migrationBuilder.CreateTable(
            name: "AchievementPrerequisites",
            columns: table => new
            {
                ContextId = table.Column<int>(type: "integer", nullable: false),
                GroupId = table.Column<int>(type: "integer", nullable: false),
                RequiredAchievementId = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AchievementPrerequisites", x => new { x.ContextId, x.GroupId, x.RequiredAchievementId });
                table.ForeignKey(
                    name: "FK_AchievementPrerequisites_AchievementPrerequisiteGroups_Cont~",
                    columns: x => new { x.ContextId, x.GroupId },
                    principalTable: "AchievementPrerequisiteGroups",
                    principalColumns: new[] { "ContextId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AchievementPrerequisites_RequiredAchievement",
                    columns: x => new { x.ContextId, x.RequiredAchievementId },
                    principalTable: "Achievements",
                    principalColumns: new[] { "ContextId", "Id" });
            });

        migrationBuilder.CreateTable(
            name: "MapProposalAchievements",
            columns: table => new
            {
                ProposalId = table.Column<long>(type: "bigint", nullable: false),
                AchievementId = table.Column<int>(type: "integer", nullable: false),
                Name = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MapProposalAchievements", x => new { x.ProposalId, x.AchievementId });
                table.ForeignKey(
                    name: "FK_MapProposalAchievements_MapProposalChanges_ProposalId",
                    column: x => x.ProposalId,
                    principalTable: "MapProposalChanges",
                    principalColumn: "ProposalId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MapProposalCategories",
            columns: table => new
            {
                ProposalId = table.Column<long>(type: "bigint", nullable: false),
                CategoryId = table.Column<int>(type: "integer", nullable: false),
                Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MapProposalCategories", x => new { x.ProposalId, x.CategoryId });
                table.ForeignKey(
                    name: "FK_MapProposalCategories_MapProposalChanges_ProposalId",
                    column: x => x.ProposalId,
                    principalTable: "MapProposalChanges",
                    principalColumn: "ProposalId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MapProposalVersions",
            columns: table => new
            {
                ProposalId = table.Column<long>(type: "bigint", nullable: false),
                SongDifficultyId = table.Column<long>(type: "bigint", nullable: false),
                PlayModeId = table.Column<int>(type: "integer", nullable: false),
                PlayModeName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                Order = table.Column<byte>(type: "smallint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MapProposalVersions", x => new { x.ProposalId, x.SongDifficultyId, x.PlayModeId });
                table.ForeignKey(
                    name: "FK_MapProposalVersions_MapProposalChanges_ProposalId",
                    column: x => x.ProposalId,
                    principalTable: "MapProposalChanges",
                    principalColumn: "ProposalId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MapProposalVersions_SongDifficulties_SongDifficultyId",
                    column: x => x.SongDifficultyId,
                    principalTable: "SongDifficulties",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateIndex(
            name: "IX_AchievementLineCheckpoints_ContextId_AchievementId",
            table: "AchievementLineCheckpoints",
            columns: new[] { "ContextId", "AchievementId" });

        migrationBuilder.CreateIndex(
            name: "IX_AchievementLines_ContextId_LegacyCategoryId",
            table: "AchievementLines",
            columns: new[] { "ContextId", "LegacyCategoryId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_AchievementPoolCategories_ContextId_CategoryId",
            table: "AchievementPoolCategories",
            columns: new[] { "ContextId", "CategoryId" });

        migrationBuilder.CreateIndex(
            name: "IX_AchievementPrerequisiteGroups_ContextId_AchievementId",
            table: "AchievementPrerequisiteGroups",
            columns: new[] { "ContextId", "AchievementId" });

        migrationBuilder.CreateIndex(
            name: "IX_AchievementPrerequisites_ContextId_RequiredAchievementId",
            table: "AchievementPrerequisites",
            columns: new[] { "ContextId", "RequiredAchievementId" });

        migrationBuilder.CreateIndex(
            name: "IX_AchievementRankedMaps_ContextId_RankedMapId",
            table: "AchievementRankedMaps",
            columns: new[] { "ContextId", "RankedMapId" });

        migrationBuilder.CreateIndex(
            name: "IX_Achievements_ContextId_CompletionXpCategoryId",
            table: "Achievements",
            columns: new[] { "ContextId", "CompletionXpCategoryId" });

        migrationBuilder.CreateIndex(
            name: "IX_Achievements_ContextId_LegacyCategoryId_LegacyLevelId",
            table: "Achievements",
            columns: new[] { "ContextId", "LegacyCategoryId", "LegacyLevelId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Achievements_ContextId_RequiredXpCategoryId",
            table: "Achievements",
            columns: new[] { "ContextId", "RequiredXpCategoryId" });

        migrationBuilder.CreateIndex(
            name: "IX_Boosts_PlayerId",
            table: "Boosts",
            column: "PlayerId");

        migrationBuilder.CreateIndex(
            name: "IX_Categories_ContextId_LegacyCategoryId",
            table: "Categories",
            columns: new[] { "ContextId", "LegacyCategoryId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Categories_ContextId_SourceCategoryId",
            table: "Categories",
            columns: new[] { "ContextId", "SourceCategoryId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Categories_GuildId_ContextId",
            table: "Categories",
            columns: new[] { "GuildId", "ContextId" });

        migrationBuilder.CreateIndex(
            name: "IX_Categories_SourceCategoryId",
            table: "Categories",
            column: "SourceCategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_ConsumedCubeCommunityTickets_DiscordId_IssuedAt",
            table: "ConsumedCubeCommunityTickets",
            columns: new[] { "DiscordId", "IssuedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ConsumedCubeCommunityTickets_ExpiresAt",
            table: "ConsumedCubeCommunityTickets",
            column: "ExpiresAt");

        migrationBuilder.CreateIndex(
            name: "IX_ConsumedCubeCommunityTickets_Subject_IssuedAt",
            table: "ConsumedCubeCommunityTickets",
            columns: new[] { "Subject", "IssuedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ContextMainAchievementLines_ContextId_LineId",
            table: "ContextMainAchievementLines",
            columns: new[] { "ContextId", "LineId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContextMembers_GuildId_PlayerId",
            table: "ContextMembers",
            columns: new[] { "GuildId", "PlayerId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContextPoint_PointsId",
            table: "ContextPoint",
            column: "PointsId");

        migrationBuilder.CreateIndex(
            name: "IX_ContextProfileItems_ContextId_AchievementId",
            table: "ContextProfileItems",
            columns: new[] { "ContextId", "AchievementId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContextProfileItems_ContextId_LineId",
            table: "ContextProfileItems",
            columns: new[] { "ContextId", "LineId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContextSyncs_GuildId_SourceContextId",
            table: "ContextSyncs",
            columns: new[] { "GuildId", "SourceContextId" });

        migrationBuilder.CreateIndex(
            name: "IX_ContextSyncs_GuildId_TargetContextId",
            table: "ContextSyncs",
            columns: new[] { "GuildId", "TargetContextId" });

        migrationBuilder.CreateIndex(
            name: "IX_Controllers_BeatLeaderControllerId",
            table: "Controllers",
            column: "BeatLeaderControllerId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Controllers_BeatLeaderKey",
            table: "Controllers",
            column: "BeatLeaderKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Controllers_ScoreSaberKey",
            table: "Controllers",
            column: "ScoreSaberKey",
            unique: true);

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

        migrationBuilder.CreateIndex(
            name: "IX_GuildScoreVerdicts_ScoreId",
            table: "GuildScoreVerdicts",
            column: "ScoreId");

        migrationBuilder.CreateIndex(
            name: "IX_Hmds_BeatLeaderHmdId",
            table: "Hmds",
            column: "BeatLeaderHmdId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Hmds_BeatLeaderKey",
            table: "Hmds",
            column: "BeatLeaderKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Hmds_ScoreSaberKey",
            table: "Hmds",
            column: "ScoreSaberKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MapProposalChanges_TargetAcceptedProposalId",
            table: "MapProposalChanges",
            column: "TargetAcceptedProposalId");

        migrationBuilder.CreateIndex(
            name: "IX_MapProposals_AcceptedById",
            table: "MapProposals",
            column: "AcceptedById");

        migrationBuilder.CreateIndex(
            name: "IX_MapProposals_AuthorId",
            table: "MapProposals",
            column: "AuthorId");

        migrationBuilder.CreateIndex(
            name: "IX_MapProposals_ClosedById",
            table: "MapProposals",
            column: "ClosedById");

        migrationBuilder.CreateIndex(
            name: "IX_MapProposals_ThreadId",
            table: "MapProposals",
            column: "ThreadId");

        migrationBuilder.CreateIndex(
            name: "IX_MapProposalVersions_SongDifficultyId",
            table: "MapProposalVersions",
            column: "SongDifficultyId");

        migrationBuilder.CreateIndex(
            name: "IX_MapProposalVotes_PlayerId",
            table: "MapProposalVotes",
            column: "PlayerId");

        migrationBuilder.CreateIndex(
            name: "IX_MapRequestThreadBoosts_ThreadId",
            table: "MapRequestThreadBoosts",
            column: "ThreadId");

        migrationBuilder.CreateIndex(
            name: "IX_MapRequestThreads_AuthorId",
            table: "MapRequestThreads",
            column: "AuthorId");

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
            name: "IX_MapVersions_PlayModeId",
            table: "MapVersions",
            column: "PlayModeId");

        migrationBuilder.CreateIndex(
            name: "IX_MapVersions_SongDifficultyId",
            table: "MapVersions",
            column: "SongDifficultyId");

        migrationBuilder.CreateIndex(
            name: "IX_MapVersions_SongId",
            table: "MapVersions",
            column: "SongId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberAchievementStats_ContextId_AchievementId",
            table: "MemberAchievementStats",
            columns: new[] { "ContextId", "AchievementId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberAchievementStats_ContextId_PlayerId",
            table: "MemberAchievementStats",
            columns: new[] { "ContextId", "PlayerId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberCategoryXp_ContextId_CategoryId",
            table: "MemberCategoryXp",
            columns: new[] { "ContextId", "CategoryId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberPointStats_CategoryId",
            table: "MemberPointStats",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberPointStats_ContextId_PointId_CategoryId",
            table: "MemberPointStats",
            columns: new[] { "ContextId", "PointId", "CategoryId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberPointStats_GuildId_ContextId_PlayerId_PointId_Categor~",
            table: "MemberPointStats",
            columns: new[] { "GuildId", "ContextId", "PlayerId", "PointId", "CategoryId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MemberPointStats_PlayerId",
            table: "MemberPointStats",
            column: "PlayerId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberPointStats_PointId",
            table: "MemberPointStats",
            column: "PointId");

        migrationBuilder.CreateIndex(
            name: "IX_MemberProfileItems_ContextId_AchievementId",
            table: "MemberProfileItems",
            columns: new[] { "ContextId", "AchievementId" });

        migrationBuilder.CreateIndex(
            name: "IX_MemberProfileItems_ContextId_LineId",
            table: "MemberProfileItems",
            columns: new[] { "ContextId", "LineId" });

        migrationBuilder.CreateIndex(
            name: "IX_Members_PlayerId",
            table: "Members",
            column: "PlayerId");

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

        migrationBuilder.CreateIndex(
            name: "IX_Players_CubeCommunityId",
            table: "Players",
            column: "CubeCommunityId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Players_HmdId",
            table: "Players",
            column: "HmdId");

        migrationBuilder.CreateIndex(
            name: "IX_Players_LinkedAccounts_BeatLeaderId",
            table: "Players",
            column: "LinkedAccounts_BeatLeaderId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Players_LinkedAccounts_BeatLeaderNativeId",
            table: "Players",
            column: "LinkedAccounts_BeatLeaderNativeId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Players_LinkedAccounts_DiscordId",
            table: "Players",
            column: "LinkedAccounts_DiscordId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Players_LinkedAccounts_MetaPCId",
            table: "Players",
            column: "LinkedAccounts_MetaPCId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Players_LinkedAccounts_ScoreSaberId",
            table: "Players",
            column: "LinkedAccounts_ScoreSaberId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Players_LinkedAccounts_ScoreSaberNativeId",
            table: "Players",
            column: "LinkedAccounts_ScoreSaberNativeId",
            unique: true,
            filter: "\"LinkedAccounts_ScoreSaberNativeId\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Players_LinkedAccounts_SteamId",
            table: "Players",
            column: "LinkedAccounts_SteamId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Points_GuildId",
            table: "Points",
            column: "GuildId");

        migrationBuilder.CreateIndex(
            name: "IX_RankedMapCategories_ContextId_CategoryId",
            table: "RankedMapCategories",
            columns: new[] { "ContextId", "CategoryId" });

        migrationBuilder.CreateIndex(
            name: "IX_RankedMapPointCurves_PointId_RankedMapId",
            table: "RankedMapPointCurves",
            columns: new[] { "PointId", "RankedMapId" });

        migrationBuilder.CreateIndex(
            name: "IX_RankedMaps_ContextId",
            table: "RankedMaps",
            column: "ContextId");

        migrationBuilder.CreateIndex(
            name: "IX_RankedMaps_GuildId",
            table: "RankedMaps",
            column: "GuildId");

        migrationBuilder.CreateIndex(
            name: "IX_RankedMaps_ThreadId",
            table: "RankedMaps",
            column: "ThreadId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_ContextId_PlayerId_RawPoints_Id",
            table: "RankedScores",
            columns: new[] { "ContextId", "PlayerId", "RawPoints", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_ContextId_PointId_RankedMapId",
            table: "RankedScores",
            columns: new[] { "ContextId", "PointId", "RankedMapId" });

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_EditedAt",
            table: "RankedScores",
            column: "EditedAt");

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_GuildId",
            table: "RankedScores",
            column: "GuildId");

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_IsSelected",
            table: "RankedScores",
            column: "IsSelected");

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_PlayerId_IsSelected",
            table: "RankedScores",
            columns: new[] { "PlayerId", "IsSelected" });

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_PointId",
            table: "RankedScores",
            column: "PointId");

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_PrevScoreId",
            table: "RankedScores",
            column: "PrevScoreId");

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_RankedMapId_PlayerId_IsSelected",
            table: "RankedScores",
            columns: new[] { "RankedMapId", "PlayerId", "IsSelected" });

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_ScoreId",
            table: "RankedScores",
            column: "ScoreId");

        migrationBuilder.CreateIndex(
            name: "IX_RankedScores_SongDifficultyId",
            table: "RankedScores",
            column: "SongDifficultyId");

        migrationBuilder.CreateIndex(
            name: "IX_Scores_HmdId",
            table: "Scores",
            column: "HmdId");

        migrationBuilder.CreateIndex(
            name: "IX_Scores_Id",
            table: "Scores",
            column: "Id",
            filter: "\"StatisticsRetry\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Scores_LeftControllerId",
            table: "Scores",
            column: "LeftControllerId");

        migrationBuilder.CreateIndex(
            name: "IX_Scores_PlayerId",
            table: "Scores",
            column: "PlayerId");

        migrationBuilder.CreateIndex(
            name: "IX_Scores_RightControllerId",
            table: "Scores",
            column: "RightControllerId");

        migrationBuilder.CreateIndex(
            name: "IX_Scores_SetAt",
            table: "Scores",
            column: "SetAt");

        migrationBuilder.CreateIndex(
            name: "IX_Scores_SongDifficultyId",
            table: "Scores",
            column: "SongDifficultyId");

        migrationBuilder.CreateIndex(
            name: "IX_Sessions_PlayerId",
            table: "Sessions",
            column: "PlayerId");

        migrationBuilder.CreateIndex(
            name: "IX_SongDifficulties_GameModeId",
            table: "SongDifficulties",
            column: "GameModeId");

        migrationBuilder.CreateIndex(
            name: "IX_SongDifficulties_SongId_GameModeId_Difficulty",
            table: "SongDifficulties",
            columns: new[] { "SongId", "GameModeId", "Difficulty" },
            unique: true);

        migrationBuilder.Sql(
            """
            ALTER TABLE "AchievementLineCheckpoints"
                ADD CONSTRAINT "UQ_AchievementLineCheckpoints_Position"
                UNIQUE ("ContextId", "LineId", "Position") DEFERRABLE INITIALLY DEFERRED;

            -- Context deletion cascades may remove the protected reference later in the transaction.
            ALTER TABLE "AchievementLineCheckpoints"
                ALTER CONSTRAINT "FK_AchievementLineCheckpoints_Achievement" DEFERRABLE INITIALLY DEFERRED;
            ALTER TABLE "AchievementPoolCategories"
                ALTER CONSTRAINT "FK_AchievementPoolCategories_Category" DEFERRABLE INITIALLY DEFERRED;
            ALTER TABLE "AchievementPrerequisites"
                ALTER CONSTRAINT "FK_AchievementPrerequisites_RequiredAchievement" DEFERRABLE INITIALLY DEFERRED;
            ALTER TABLE "Achievements"
                ALTER CONSTRAINT "FK_Achievements_CompletionXpCategory" DEFERRABLE INITIALLY DEFERRED,
                ALTER CONSTRAINT "FK_Achievements_RequiredXpCategory" DEFERRABLE INITIALLY DEFERRED;
            ALTER TABLE "ContextProfileItems"
                ALTER CONSTRAINT "FK_ContextProfileItems_Achievement" DEFERRABLE INITIALLY DEFERRED,
                ALTER CONSTRAINT "FK_ContextProfileItems_Line" DEFERRABLE INITIALLY DEFERRED;
            ALTER TABLE "MemberProfileItems"
                ALTER CONSTRAINT "FK_MemberProfileItems_Achievement" DEFERRABLE INITIALLY DEFERRED,
                ALTER CONSTRAINT "FK_MemberProfileItems_Line" DEFERRABLE INITIALLY DEFERRED;

            CREATE FUNCTION check_achievement_map_pool() RETURNS trigger
                LANGUAGE plpgsql AS $$
            DECLARE
                affected_ids integer[];
                achievement_id integer;
                context_id integer;
                achievement_type smallint;
                category_match smallint;
            BEGIN
                IF TG_TABLE_NAME = 'Achievements' THEN
                    affected_ids := ARRAY[NEW."Id"];
                ELSIF TG_OP = 'INSERT' THEN
                    affected_ids := ARRAY[NEW."AchievementId"];
                ELSIF TG_OP = 'DELETE' THEN
                    affected_ids := ARRAY[OLD."AchievementId"];
                ELSE
                    affected_ids := ARRAY[OLD."AchievementId", NEW."AchievementId"];
                END IF;

                FOR achievement_id IN SELECT DISTINCT id FROM unnest(affected_ids) AS affected(id) ORDER BY id LOOP
                    IF TG_TABLE_NAME = 'Achievements' THEN
                        SELECT "ContextId", "type", "CategoryMatch" INTO context_id, achievement_type, category_match
                        FROM "Achievements" WHERE "Id" = achievement_id;
                    ELSE
                        -- Version the owner row to serialize concurrent edits to the same pool.
                        UPDATE "Achievements" SET "CategoryMatch" = "CategoryMatch"
                        WHERE "Id" = achievement_id
                        RETURNING "ContextId", "type", "CategoryMatch" INTO context_id, achievement_type, category_match;
                    END IF;

                    IF NOT FOUND THEN
                        CONTINUE;
                    END IF;

                    IF COALESCE(category_match IN (4, 5), false) <> EXISTS (
                        SELECT FROM "AchievementPoolCategories"
                        WHERE "ContextId" = context_id AND "AchievementId" = achievement_id
                    ) THEN
                        RAISE check_violation USING
                            CONSTRAINT = 'CK_AchievementPoolCategories_Filter',
                            MESSAGE = 'Only selected-category filters can have pool categories, and they require at least one.';
                    END IF;

                    IF achievement_type <> 2 AND EXISTS (
                        SELECT FROM "AchievementRankedMaps"
                        WHERE "ContextId" = context_id AND "AchievementId" = achievement_id
                    ) THEN
                        RAISE check_violation USING
                            CONSTRAINT = 'CK_AchievementRankedMaps_Type',
                            MESSAGE = 'Only ranked-map-list achievements can have explicit map entries.';
                    END IF;
                END LOOP;
                RETURN NULL;
            END;
            $$;

            CREATE CONSTRAINT TRIGGER "CK_Achievements_MapPool_Insert"
                AFTER INSERT ON "Achievements" DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION check_achievement_map_pool();
            CREATE CONSTRAINT TRIGGER "CK_Achievements_MapPool_Update"
                AFTER UPDATE ON "Achievements" DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW WHEN ((OLD."type", OLD."CategoryMatch") IS DISTINCT FROM (NEW."type", NEW."CategoryMatch"))
                EXECUTE FUNCTION check_achievement_map_pool();
            CREATE CONSTRAINT TRIGGER "CK_AchievementPoolCategories_Filter"
                AFTER INSERT OR UPDATE OR DELETE ON "AchievementPoolCategories" DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION check_achievement_map_pool();
            CREATE CONSTRAINT TRIGGER "CK_AchievementRankedMaps_Type"
                AFTER INSERT OR UPDATE ON "AchievementRankedMaps" DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION check_achievement_map_pool();
            """);

        // Separate GiST indexes keep distant Quest and Steam IDs from spanning the Meta PC range.
        migrationBuilder.Sql("""
            CREATE FUNCTION platform_ids(min_id numeric, max_id numeric, VARIADIC ids numeric[])
                RETURNS nummultirange LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$
                SELECT range_agg(numrange(id, id, '[]'))
                FROM unnest(ids) AS account(id)
                WHERE id BETWEEN min_id AND max_id;
            $$;

            ALTER TABLE "Players"
                ADD CONSTRAINT "EX_Players_SteamId" EXCLUDE USING gist (
                    platform_ids(70000000000000000, 99999999999999999,
                        "LinkedAccounts_SteamId", "LinkedAccounts_BeatLeaderId", "LinkedAccounts_ScoreSaberId") WITH &&
                ),
                ADD CONSTRAINT "EX_Players_MetaPCId" EXCLUDE USING gist (
                    platform_ids(100000000000000, 69999999999999999,
                        "LinkedAccounts_MetaPCId", "LinkedAccounts_BeatLeaderId", "LinkedAccounts_ScoreSaberId") WITH &&
                ),
                ADD CONSTRAINT "EX_Players_BeatLeaderNativeId" EXCLUDE USING gist (
                    platform_ids(1, 99999999,
                        "LinkedAccounts_BeatLeaderNativeId", "LinkedAccounts_BeatLeaderId") WITH &&
                );
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AchievementLineCheckpoints");

        migrationBuilder.DropTable(
            name: "AchievementPoolCategories");

        migrationBuilder.DropTable(
            name: "AchievementPrerequisites");

        migrationBuilder.DropTable(
            name: "AchievementRankedMaps");

        migrationBuilder.DropTable(
            name: "Boosts");

        migrationBuilder.DropTable(
            name: "ConsumedCubeCommunityTickets");

        migrationBuilder.DropTable(
            name: "ContextMainAchievementLines");

        migrationBuilder.DropTable(
            name: "ContextPoint");

        migrationBuilder.DropTable(
            name: "ContextProfileItems");

        migrationBuilder.DropTable(
            name: "ContextSyncs");

        migrationBuilder.DropTable(
            name: "GuildApplications");

        migrationBuilder.DropTable(
            name: "GuildModerationEntries");

        migrationBuilder.DropTable(
            name: "GuildScoreVerdicts");

        migrationBuilder.DropTable(
            name: "LegacyAchievementLineImports");

        migrationBuilder.DropTable(
            name: "MapProposalAchievements");

        migrationBuilder.DropTable(
            name: "MapProposalCategories");

        migrationBuilder.DropTable(
            name: "MapProposalVersions");

        migrationBuilder.DropTable(
            name: "MapProposalVotes");

        migrationBuilder.DropTable(
            name: "MapRequestThreadBoosts");

        migrationBuilder.DropTable(
            name: "MapVersions");

        migrationBuilder.DropTable(
            name: "MemberAchievementProfiles");

        migrationBuilder.DropTable(
            name: "MemberAchievementStats");

        migrationBuilder.DropTable(
            name: "MemberCategoryXp");

        migrationBuilder.DropTable(
            name: "MemberPointStats");

        migrationBuilder.DropTable(
            name: "MemberProfileItems");

        migrationBuilder.DropTable(
            name: "PlayerNotifications");

        migrationBuilder.DropTable(
            name: "RankedMapCategories");

        migrationBuilder.DropTable(
            name: "RankedMapPointCurves");

        migrationBuilder.DropTable(
            name: "RankedScores");

        migrationBuilder.DropTable(
            name: "Sessions");

        migrationBuilder.DropTable(
            name: "AchievementPrerequisiteGroups");

        migrationBuilder.DropTable(
            name: "MapProposalChanges");

        migrationBuilder.DropTable(
            name: "PlayModes");

        migrationBuilder.DropTable(
            name: "ContextMembers");

        migrationBuilder.DropTable(
            name: "AchievementLines");

        migrationBuilder.DropTable(
            name: "Points");

        migrationBuilder.DropTable(
            name: "RankedMaps");

        migrationBuilder.DropTable(
            name: "Scores");

        migrationBuilder.DropTable(
            name: "Achievements");

        migrationBuilder.DropTable(
            name: "MapProposals");

        migrationBuilder.DropTable(
            name: "Members");

        migrationBuilder.DropTable(
            name: "Controllers");

        migrationBuilder.DropTable(
            name: "SongDifficulties");

        migrationBuilder.DropTable(
            name: "Categories");

        migrationBuilder.DropTable(
            name: "MapRequestThreads");

        migrationBuilder.DropTable(
            name: "GameModes");

        migrationBuilder.DropTable(
            name: "Songs");

        migrationBuilder.DropTable(
            name: "Contexts");

        migrationBuilder.DropTable(
            name: "Players");

        migrationBuilder.DropTable(
            name: "Guilds");

        migrationBuilder.DropTable(
            name: "Hmds");

        migrationBuilder.Sql("DROP FUNCTION check_achievement_map_pool();");
        migrationBuilder.Sql("DROP FUNCTION platform_ids(numeric, numeric, numeric[]);");
    }
}
