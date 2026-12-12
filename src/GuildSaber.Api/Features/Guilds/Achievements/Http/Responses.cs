using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Guilds.Achievements.Http;

public static class AchievementResponses
{
    public sealed record AchievementView(
        AchievementId Id,
        ContextId ContextId,
        AchievementRequests.AchievementInfo Info,
        AchievementRequests.Requirement Requirement,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        AchievementRequests.DiscordBindings? DiscordBindings,
        bool HideUntilEarned,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        AchievementRequests.CompletionXpReward? CompletionReward,
        PrerequisiteGroup[] PrerequisiteGroups,
        bool ExcludeFromRankedMaps);

    public sealed record AchievementEdit(
        AchievementId Id,
        ContextId ContextId,
        AchievementRequests.AchievementInfo Info,
        AchievementRequests.Requirement Requirement,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        AchievementRequests.DiscordBindings? DiscordBindings,
        bool HideUntilEarned,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        AchievementRequests.CompletionXpReward? CompletionReward,
        AchievementEditPrerequisiteGroup[] PrerequisiteGroups,
        bool ExcludeFromRankedMaps)
    {
        public AchievementRequests.SaveAchievement ToSaveRequest() => new(
            Info: Info,
            Requirement: Requirement,
            DiscordBindings: DiscordBindings,
            HideUntilEarned: HideUntilEarned,
            CompletionReward: CompletionReward,
            PrerequisiteGroups: PrerequisiteGroups
                .Select(x => new AchievementRequests.PrerequisiteGroup(x.RequiredCount, x.AchievementIds))
                .ToArray(),
            ExcludeFromRankedMaps: ExcludeFromRankedMaps);
    }

    public sealed record AchievementEditPrerequisiteGroup(
        AchievementPrerequisiteGroupId Id,
        int RequiredCount,
        AchievementId[] AchievementIds);

    /// <summary>A visible achievement whose pass requirement includes the ranked map.</summary>
    /// <param name="Id">Achievement identifier, also used to look up its cover.</param>
    /// <param name="Info">Achievement display name and color.</param>
    /// <param name="Requirement">Matching pass rule, including its per-pass reward.</param>
    /// <param name="CompletionReward">Separate reward for earning the achievement, if configured.</param>
    /// <param name="HideUntilEarned">True when earning this achievement revealed it to the viewer.</param>
    public sealed record AchievementSummary(
        AchievementId Id,
        AchievementRequests.AchievementInfo Info,
        AchievementRequests.Requirement Requirement,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        AchievementRequests.CompletionXpReward? CompletionReward,
        bool HideUntilEarned);

    public sealed record PrerequisiteGroup(int RequiredCount, AchievementReference[] Achievements);

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Visible), "Visible")]
    [JsonDerivedType(typeof(Hidden), "Hidden")]
    public closed record AchievementReference
    {
        public sealed record Visible(AchievementId AchievementId, string Name) : AchievementReference;
        public sealed record Hidden : AchievementReference;
    }

    public sealed record AchievementDeletionConflict(
        int Status,
        string Title,
        string Detail,
        string Code,
        AchievementPrerequisiteReference[] References,
        AchievementMapPoolCategoryReference[] MapPoolReferences,
        DeletionReference[] Dependencies,
        string? Type = null,
        string? Instance = null,
        string? TraceId = null)
    {
        public const string ErrorCode = "achievement_prerequisite_in_use";
        public const string MapPoolErrorCode = "achievement_map_pool_category_in_use";
        public const string AchievementInUse = "achievement_in_use";
        public const string LineInUse = "achievement_line_in_use";
        public const string CategoryInUse = "achievement_category_in_use";
    }

    public sealed record AchievementPrerequisiteReference(
        AchievementId AchievementId,
        string Name,
        AchievementId[] PrerequisiteIds);

    public sealed record AchievementMapPoolCategoryReference(
        AchievementId AchievementId,
        string Name,
        CategoryId CategoryId);

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Prerequisite), "Prerequisite")]
    [JsonDerivedType(typeof(LineCheckpoint), "LineCheckpoint")]
    [JsonDerivedType(typeof(DefaultProfileItem), "DefaultProfileItem")]
    [JsonDerivedType(typeof(MapPoolCategory), "MapPoolCategory")]
    [JsonDerivedType(typeof(RequiredXpCategory), "RequiredXpCategory")]
    [JsonDerivedType(typeof(CompletionXpCategory), "CompletionXpCategory")]
    public closed record DeletionReference
    {
        public sealed record Prerequisite(
            AchievementId AchievementId,
            string Name,
            AchievementPrerequisiteGroupId GroupId,
            AchievementId[] PrerequisiteIds) : DeletionReference;

        public sealed record LineCheckpoint(AchievementLineId LineId, string Name) : DeletionReference;
        public sealed record DefaultProfileItem(int Position) : DeletionReference;

        public sealed record MapPoolCategory(AchievementId AchievementId, string Name, CategoryId CategoryId)
            : DeletionReference;

        public sealed record RequiredXpCategory(AchievementId AchievementId, string Name, CategoryId CategoryId)
            : DeletionReference;

        public sealed record CompletionXpCategory(AchievementId AchievementId, string Name, CategoryId CategoryId)
            : DeletionReference;
    }
}