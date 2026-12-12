using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Guilds.Achievements.Http;

public static class AchievementRequests
{
    /// <param name="Info">Display name and color.</param>
    /// <param name="Requirement">Completion requirement. Update requests retain the existing requirement type.</param>
    /// <param name="DiscordBindings">Optional Discord integration settings. Omit or set to null to clear the bindings.</param>
    /// <param name="HideUntilEarned">Reveal this achievement to a player after they earn it. Defaults to false.</param>
    /// <param name="CompletionReward">Optional XP reward while the achievement is earned.</param>
    /// <param name="PrerequisiteGroups">Every group must be satisfied. Omit for an achievement with no prerequisites.</param>
    /// <param name="ExcludeFromRankedMaps">
    /// Omit this achievement from ranked map summaries even after it is earned. Progress and XP are unchanged.
    /// Defaults to false.
    /// </param>
    public sealed record SaveAchievement(
        [property: Required] AchievementInfo Info,
        [property: Required] Requirement Requirement,
        DiscordBindings? DiscordBindings = null,
        bool HideUntilEarned = false,
        CompletionXpReward? CompletionReward = null,
        PrerequisiteGroup[]? PrerequisiteGroups = null,
        bool ExcludeFromRankedMaps = false);

    /// <param name="Name">Display name, between 1 and 32 characters.</param>
    /// <param name="Color">Display color as a signed ARGB integer.</param>
    public sealed record AchievementInfo(
        [property: Required, StringLength(32, MinimumLength = 1)] string Name,
        [property: JsonRequired] int Color);

    /// <summary>Discord integration settings for an achievement.</summary>
    /// <param name="RoleId">ID of the Discord role to award on completion.</param>
    public sealed record DiscordBindings([property: JsonRequired] DiscordRoleId RoleId);

    /// <param name="Amount">XP credited to the context balance while the achievement is earned.</param>
    /// <param name="CategoryId">Optional category balance to credit in addition to the context balance.</param>
    public sealed record CompletionXpReward([property: JsonRequired] Xp Amount, CategoryId? CategoryId = null);

    /// <param name="RequiredCount">Minimum number of the listed achievements to earn.</param>
    /// <param name="AchievementIds">Distinct IDs of other achievements in this context.</param>
    public sealed record PrerequisiteGroup(
        [property: JsonRequired, Range(1, int.MaxValue)] int RequiredCount,
        [property: Required, MinLength(1)] AchievementId[] AchievementIds);

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(AllMaps), "AllMaps")]
    [JsonDerivedType(typeof(Uncategorized), "Uncategorized")]
    [JsonDerivedType(typeof(AnyTagged), "AnyTagged")]
    [JsonDerivedType(typeof(AnySelected), "AnySelected")]
    [JsonDerivedType(typeof(AllSelected), "AllSelected")]
    public closed record CategoryFilter
    {
        public sealed record AllMaps : CategoryFilter;
        public sealed record Uncategorized : CategoryFilter;
        public sealed record AnyTagged : CategoryFilter;
        public sealed record AnySelected([property: Required, MinLength(1)] CategoryId[] CategoryIds) : CategoryFilter;
        public sealed record AllSelected([property: Required, MinLength(1)] CategoryId[] CategoryIds) : CategoryFilter;
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(RankedMapList), "RankedMapList")]
    [JsonDerivedType(typeof(DiffStar), "DiffStar")]
    [JsonDerivedType(typeof(AccStar), "AccStar")]
    [JsonDerivedType(typeof(XpThreshold), "XpThreshold")]
    [JsonDerivedType(typeof(Milestone), "Milestone")]
    public closed record Requirement
    {
        /// <param name="RequiredPassCount">Number of qualifying ranked maps to pass.</param>
        /// <param name="CategoryFilter">Optional category filter. Defaults to all maps in the pool.</param>
        /// <param name="PerPassXp">Optional XP per qualifying map pass, including while prerequisites are unmet.</param>
        public closed record Pass(
            [property: JsonRequired] uint RequiredPassCount,
            CategoryFilter? CategoryFilter,
            Xp? PerPassXp) : Requirement;

        /// <param name="RequiredPassCount">Number of qualifying ranked maps to pass.</param>
        /// <param name="CategoryFilter">Optional category filter. Defaults to all maps in the pool.</param>
        /// <param name="PerPassXp">Optional XP per qualifying map pass, including while prerequisites are unmet.</param>
        public sealed record RankedMapList(
            uint RequiredPassCount,
            CategoryFilter? CategoryFilter = null,
            Xp? PerPassXp = null)
            : Pass(RequiredPassCount, CategoryFilter, PerPassXp);

        /// <param name="MinStar">Inclusive difficulty-star lower bound.</param>
        /// <param name="RequiredPassCount">Number of qualifying ranked maps to pass.</param>
        /// <param name="MaxStar">Exclusive upper bound. Omit for an unbounded range.</param>
        /// <param name="CategoryFilter">Optional category filter. Defaults to all maps in the pool.</param>
        /// <param name="PerPassXp">Optional XP per qualifying map pass, including while prerequisites are unmet.</param>
        public sealed record DiffStar(
            [property: JsonRequired] DifficultyStar MinStar,
            uint RequiredPassCount,
            DifficultyStar? MaxStar = null,
            CategoryFilter? CategoryFilter = null,
            Xp? PerPassXp = null)
            : Pass(RequiredPassCount, CategoryFilter, PerPassXp);

        /// <param name="MinStar">Inclusive accuracy-star lower bound.</param>
        /// <param name="RequiredPassCount">Number of qualifying ranked maps to pass.</param>
        /// <param name="MaxStar">Exclusive upper bound. Omit for an unbounded range.</param>
        /// <param name="CategoryFilter">Optional category filter. Defaults to all maps in the pool.</param>
        /// <param name="PerPassXp">Optional XP per qualifying map pass, including while prerequisites are unmet.</param>
        public sealed record AccStar(
            [property: JsonRequired] AccuracyStar MinStar,
            uint RequiredPassCount,
            AccuracyStar? MaxStar = null,
            CategoryFilter? CategoryFilter = null,
            Xp? PerPassXp = null)
            : Pass(RequiredPassCount, CategoryFilter, PerPassXp);

        /// <param name="RequiredXp">XP needed to earn the achievement.</param>
        /// <param name="RequiredXpCategoryId">Category balance to check. Omit to check the context balance.</param>
        public sealed record XpThreshold(
            [property: JsonRequired] Xp RequiredXp,
            CategoryId? RequiredXpCategoryId = null)
            : Requirement;

        /// <summary>An achievement earned by satisfying its prerequisite groups.</summary>
        public sealed record Milestone : Requirement;
    }
}