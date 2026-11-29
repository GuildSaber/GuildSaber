using System.Text.Json.Serialization;
using GuildSaber.Api.Features.Guilds.Achievements.Http;

namespace GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;

public static class AchievementLineResponses
{
    public sealed record LineSummary(
        AchievementLineId Id,
        string Name,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AchievementId[]? CheckpointIds = null);

    public sealed record LineCatalog(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] AchievementLineId? MainLineId,
        LineSummary[] Lines);

    public sealed record LineDefinition(AchievementLineId Id, string Name, AchievementId[] AchievementIds);
    public sealed record Line(AchievementLineId Id, string Name, Checkpoint[] Checkpoints);

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Visible), "Visible")]
    [JsonDerivedType(typeof(Hidden), "Hidden")]
    public closed record Checkpoint
    {
        public sealed record Visible(AchievementResponses.AchievementView Achievement) : Checkpoint;
        public sealed record Hidden : Checkpoint;
    }
}