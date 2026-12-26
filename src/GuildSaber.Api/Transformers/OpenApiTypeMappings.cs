using System.Globalization;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.OpenApi;
using LegacyCategoryId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingCategory.LegacyCategoryId;

namespace GuildSaber.Api.Transformers;

public static class OpenApiTypeMappings
{
    public static void RegisterGuildSaberTypeMappings()
    {
        OpenApiTypeTransformer.MapType<GuildId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        OpenApiTypeTransformer.MapType<GuildApplicationId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Format = "uuid" });
        var pointIdSchema = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };
        var contextIdSchema = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };

        OpenApiTypeTransformer.MapType<PointId>(pointIdSchema);
        OpenApiTypeTransformer.MapType<PointId[]>(new OpenApiSchema
            { Type = JsonSchemaType.Array, Items = pointIdSchema });
        OpenApiTypeTransformer.MapType<ContextId>(contextIdSchema);
        OpenApiTypeTransformer.MapType<ContextId[]>(new OpenApiSchema
            { Type = JsonSchemaType.Array, Items = contextIdSchema });
        OpenApiTypeTransformer.MapType<PlayerId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        var achievementIdSchema = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };
        OpenApiTypeTransformer.MapType<AchievementId>(achievementIdSchema);
        OpenApiTypeTransformer.MapType<AchievementId[]>(new OpenApiSchema
            { Type = JsonSchemaType.Array, Items = achievementIdSchema });
        OpenApiTypeTransformer.MapType<AchievementLineId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        OpenApiTypeTransformer.MapType<AchievementPrerequisiteGroupId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        var categoryIdSchema = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };
        OpenApiTypeTransformer.MapType<CategoryId>(categoryIdSchema);
        OpenApiTypeTransformer.MapType<LegacyCategoryId>(categoryIdSchema);
        OpenApiTypeTransformer.MapType<CategoryId[]>(new OpenApiSchema
            { Type = JsonSchemaType.Array, Items = categoryIdSchema });
        OpenApiTypeTransformer.MapType<HmdId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int16" });
        OpenApiTypeTransformer.MapType<ControllerId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int16" });
        OpenApiTypeTransformer.MapType<BeatLeaderHmdId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        OpenApiTypeTransformer.MapType<BeatLeaderControllerId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        OpenApiTypeTransformer.MapType<DiscordId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["123456789012345678"], Format = "int64" });
        OpenApiTypeTransformer.MapType<SteamId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["76561198000000000"], Format = "int64" });
        OpenApiTypeTransformer.MapType<MetaPCId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["1234567890123456"], Format = "int64" });
        OpenApiTypeTransformer.MapType<BeatLeaderNativeId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["711"], Format = "int64" });
        OpenApiTypeTransformer.MapType<ScoreSaberNativeId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["9100000000000000001"] });
        OpenApiTypeTransformer.MapType<ScoreSaberId>(new OpenApiSchema
        {
            Type = JsonSchemaType.String, Examples = ["76561198000000000", "1234567890123456", "9100000000000000001"]
        });
        OpenApiTypeTransformer.MapType<BeatLeaderId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["76561198000000000"], Format = "int64" });
        OpenApiTypeTransformer.MapType<PlatformAccountId>(new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Examples = ["76561198000000000", "1234567890123456", "711", "9100000000000000001"]
        });
        OpenApiTypeTransformer.MapType<DiscordGuildId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["987654321098765432"] });
        OpenApiTypeTransformer.MapType<DiscordChannelId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["987654321098765432"] });
        OpenApiTypeTransformer.MapType<DiscordRoleId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["987654321098765432"] });

        OpenApiTypeTransformer.MapType<ScoreId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        OpenApiTypeTransformer.MapType<BeatLeaderScoreId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        OpenApiTypeTransformer.MapType<ScoreSaberScoreId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        OpenApiTypeTransformer.MapType<RankedScoreId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["123456789"] });
        OpenApiTypeTransformer.MapType<RankedMapId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["123456789"] });
        OpenApiTypeTransformer.MapType<MapRequestThreadId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["123456789"] });
        OpenApiTypeTransformer.MapType<MapProposalId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["123456789"] });
        OpenApiTypeTransformer.MapType<NotificationId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["123456789"] });

        OpenApiTypeTransformer.MapType<BeatSaverKey>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["a3c3"] });
        OpenApiTypeTransformer.MapType<SongHash>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["ABCD1234EFGH5678IJKL9012MNOP3456QRST7890"] });
        OpenApiTypeTransformer.MapType<SSLeaderboardId>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32" });
        OpenApiTypeTransformer.MapType<SSGameMode>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["SoloStandard"] });
        OpenApiTypeTransformer.MapType<BLLeaderboardId>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["a3c391"] });
        OpenApiTypeTransformer.MapType<RankedMapRequests.EModifiers>(new OpenApiSchema
            { Examples = [nameof(RankedMapRequests.EModifiers.None)] });
        OpenApiTypeTransformer.MapType<MaxScore>(new OpenApiSchema
            { Type = JsonSchemaType.Integer, Format = "int32", Minimum = "1" });
        OpenApiTypeTransformer.MapType<NJS>(new OpenApiSchema
            { Type = JsonSchemaType.Number, Format = "float" });
        var starSchema = new OpenApiSchema
        {
            Type = JsonSchemaType.Number,
            Format = "float",
            Minimum = "0",
            Maximum = float.MaxValue.ToString("R", CultureInfo.InvariantCulture)
        };
        OpenApiTypeTransformer.MapType<DifficultyStar>(starSchema);
        OpenApiTypeTransformer.MapType<AccuracyStar>(starSchema);
        OpenApiTypeTransformer.MapType<Name_2_50>(new OpenApiSchema
            { Type = JsonSchemaType.String, Examples = ["GuildSaber"] });
        OpenApiTypeTransformer.MapType<Accuracy>(new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Description = "Accuracy percentage from 0 to 100.",
            Examples = ["95.5"]
        });
        OpenApiTypeTransformer.MapType<Xp>(new OpenApiSchema
        {
            Type = JsonSchemaType.Number,
            Format = "float",
            Minimum = Xp.MinValue.ToString(CultureInfo.InvariantCulture),
            Maximum = Xp.MaxValue.ToString("R", CultureInfo.InvariantCulture)
        });
    }
}