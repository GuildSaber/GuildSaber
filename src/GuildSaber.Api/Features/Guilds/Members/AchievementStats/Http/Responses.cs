using System.Text.Json.Serialization;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Common.Extra;

namespace GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http;

public static class AchievementStatResponses
{
    public sealed record MemberAchievementProgress(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] LineProgress? MainLine,
        ProfileItemProgress[] ProfileItems,
        TrophiesData Trophies);

    public sealed record LineProgress(
        AchievementLineId Id,
        string Name,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CheckpointProgress? Current,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CheckpointProgress? Next,
        Xp? NextXpStart = null);

    public sealed record LineProgressDetail(AchievementLineId Id, string Name, CheckpointProgress[] Checkpoints);

    public sealed record DiscordAchievementProgress(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] AchievementId? MainCheckpointId,
        DiscordAchievementState[] Achievements);

    public sealed record DiscordAchievementState(
        AchievementId AchievementId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] DiscordRoleId? DiscordRoleId,
        bool IsEarned);

    public sealed record CheckpointAchievement(AchievementId Id, AchievementRequests.AchievementInfo Info);

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Visible), "Visible")]
    [JsonDerivedType(typeof(Hidden), "Hidden")]
    public closed record CheckpointProgress
    {
        public sealed record Visible(
            CheckpointAchievement Achievement,
            bool IsEarned,
            RequirementProgress Requirement,
            PrerequisiteProgress[] UnsatisfiedPrerequisiteGroups) : CheckpointProgress;

        public sealed record Hidden : CheckpointProgress;
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Pass), "Pass")]
    [JsonDerivedType(typeof(XpThreshold), "XpThreshold")]
    [JsonDerivedType(typeof(Milestone), "Milestone")]
    public closed record RequirementProgress
    {
        public sealed record Pass(int PassCount, uint RequiredPassCount, int TotalMapCount) : RequirementProgress;

        public sealed record XpThreshold(
            Xp CurrentXp,
            Xp RequiredXp,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CategoryId? RequiredXpCategoryId)
            : RequirementProgress;

        public sealed record Milestone : RequirementProgress;
    }

    public sealed record PrerequisiteProgress(
        int EarnedCount,
        int RequiredCount,
        AchievementResponses.AchievementReference[] Achievements);

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Achievement), "Achievement")]
    [JsonDerivedType(typeof(Line), "Line")]
    public closed record ProfileItemProgress
    {
        public sealed record Achievement(CheckpointProgress Checkpoint) : ProfileItemProgress;
        public sealed record Line(LineProgress Progress) : ProfileItemProgress;
    }
}