using System.Globalization;
using Discord;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;

namespace GuildSaber.DiscordBot.Core.Extensions;

public static class AchievementExtensions
{
    extension(Requirement requirement)
    {
        public string KindName => requirement switch
        {
            Requirement.RankedMapList => "Map list",
            Requirement.DiffStar => "Difficulty stars",
            Requirement.AccStar => "Accuracy stars",
            Requirement.XpThreshold => "XP threshold",
            Requirement.Milestone => "Milestone"
        };

        public string Summary => requirement switch
        {
            Requirement.RankedMapList list => $"Pass {MapCount(list.RequiredPassCount)} from the map list",
            Requirement.DiffStar diff => $"Pass {MapCount(diff.RequiredPassCount)} from {diff.MinStar}"
                                         + (diff.MaxStar is { } max ? $" to under {max}" : "") + " difficulty stars",
            Requirement.AccStar acc => $"Pass {MapCount(acc.RequiredPassCount)} from {acc.MinStar}"
                                       + (acc.MaxStar is { } max ? $" to under {max}" : "") + " accuracy stars",
            Requirement.XpThreshold xp => $"Reach {xp.RequiredXp} XP",
            Requirement.Milestone => "Meet the prerequisites"
        };
    }

    public static string DescribeUnlock(
        this AchievementResponses.AchievementView achievement,
        IReadOnlyCollection<CategoryResponses.Category> categories)
    {
        var requirement = achievement.Requirement switch
        {
            Requirement.XpThreshold xp => $"Reached {FormatXp(xp.RequiredXp)} " +
                                          $"{(xp.RequiredXpCategoryId is { } id ? CategoryName(id, categories) : "context")} XP",
            Requirement.Pass pass => pass.Summary +
                                     (pass.CategoryFilter is null ? "" : $" · {DescribePool(pass, categories)}"),
            _ when achievement.PrerequisiteGroups.Length > 0 => "Prerequisites met",
            _ => null
        };
        var text = $"**{Format.Sanitize(achievement.Info.Name.ReplaceLineEndings(" "))}**";
        if (requirement is not null)
            text += $"\n-# {requirement}";
        if (achievement.CompletionReward is { } reward && reward.Amount > default(Xp))
            text += $"\n-# Completion reward · {DescribeReward(reward, categories)}";
        return text;
    }

    extension(CategoryFilter? filter)
    {
        public CategoryId[] CategoryIds => filter switch
        {
            CategoryFilter.AnySelected any => any.CategoryIds,
            CategoryFilter.AllSelected all => all.CategoryIds,
            _ => []
        };
    }

    extension(SaveAchievement definition)
    {
        public IEnumerable<CategoryId> ReferencedCategories()
        {
            if (definition.Requirement is Requirement.Pass pass)
                foreach (var id in pass.CategoryFilter.CategoryIds)
                    yield return id;

            if (definition.Requirement is Requirement.XpThreshold { RequiredXpCategoryId: { } xpCategory })
                yield return xpCategory;

            if (definition.CompletionReward?.CategoryId is { } rewardCategory)
                yield return rewardCategory;
        }

        public bool HasSameValues(SaveAchievement other)
        {
            var left = definition.Requirement;
            var right = other.Requirement;
            var sameRequirement = (left, right) switch
            {
                (Requirement.Pass pass, Requirement.Pass previous) =>
                    pass with { CategoryFilter = null } == previous with { CategoryFilter = null } &&
                    pass.CategoryFilter?.GetType() == previous.CategoryFilter?.GetType() &&
                    pass.CategoryFilter.CategoryIds.SequenceEqual(previous.CategoryFilter.CategoryIds),
                _ => left == right
            };
            var groups = definition.PrerequisiteGroups ?? [];
            var previousGroups = other.PrerequisiteGroups ?? [];
            return sameRequirement && definition.Info == other.Info &&
                   definition.DiscordBindings == other.DiscordBindings &&
                   definition.HideUntilEarned == other.HideUntilEarned &&
                   definition.CompletionReward == other.CompletionReward &&
                   groups.Length == previousGroups.Length && groups.Zip(previousGroups).All(pair =>
                       pair.First.RequiredCount == pair.Second.RequiredCount &&
                       pair.First.AchievementIds.SequenceEqual(pair.Second.AchievementIds));
        }

        public string DescribeValues(
            SaveAchievement saved, IReadOnlyCollection<CategoryResponses.Category> categories, bool onlyChanges = false)
            => string.Join("\n", new (string Label, string Before, string After)[]
                {
                    ("Name", Format.Sanitize(saved.Info.Name), Format.Sanitize(definition.Info.Name)),
                    ("Color", $"#{(uint)saved.Info.Color:X8}", $"#{(uint)definition.Info.Color:X8}"),
                    ("Completion rule", saved.Requirement.Summary, definition.Requirement.Summary),
                    ("Map pool", DescribePool(saved.Requirement, categories),
                        DescribePool(definition.Requirement, categories)),
                    ("Completion XP", DescribeReward(saved.CompletionReward, categories),
                        DescribeReward(definition.CompletionReward, categories)),
                    ("XP per pass", (saved.Requirement as Requirement.Pass)?.PerPassXp?.ToString() ?? "None",
                        (definition.Requirement as Requirement.Pass)?.PerPassXp?.ToString() ?? "None"),
                    ("Discord role", DescribeRole(saved.DiscordBindings), DescribeRole(definition.DiscordBindings)),
                    ("Prerequisites", DescribeGroups(saved.PrerequisiteGroups),
                        DescribeGroups(definition.PrerequisiteGroups)),
                    ("Visibility", saved.HideUntilEarned ? "Hidden until earned" : "Visible",
                        definition.HideUntilEarned ? "Hidden until earned" : "Visible")
                }.Where(row => !onlyChanges || row.Before != row.After)
                .Select(row => $"**{row.Label}** · " +
                               (row.Before == row.After ? row.After : $"{row.Before} → {row.After}")));
    }

    private static string DescribePool(Requirement requirement,
                                       IReadOnlyCollection<CategoryResponses.Category> categories)
        => requirement switch
        {
            Requirement.XpThreshold { RequiredXpCategoryId: { } id } => CategoryName(id, categories),
            Requirement.Pass { CategoryFilter: CategoryFilter.Uncategorized } => "Uncategorized",
            Requirement.Pass { CategoryFilter: CategoryFilter.AnyTagged } => "Any tagged map",
            Requirement.Pass { CategoryFilter: CategoryFilter.AnySelected(var ids) } =>
                "Any of " + CategoryNames(ids, categories),
            Requirement.Pass { CategoryFilter: CategoryFilter.AllSelected(var ids) } =>
                "All of " + CategoryNames(ids, categories),
            Requirement.Pass => "All maps in the pool",
            _ => "Context"
        };

    private static string CategoryName(CategoryId id, IEnumerable<CategoryResponses.Category> categories)
        => categories.Where(x => x.Id == id).Select(x => Format.Sanitize(x.Info.Name.ReplaceLineEndings(" ")))
                .FirstOrDefault() ?? $"Category #{id}";

    private static string CategoryNames(CategoryId[] ids, IReadOnlyCollection<CategoryResponses.Category> categories)
        => string.Join(", ", ids.Take(6).Select(id => CategoryName(id, categories))) + (ids.Length > 6 ? ", …" : "");

    private static string MapCount(uint count) => count == 1 ? "1 map" : $"{count:N0} maps";

    private static string FormatXp(float amount) => amount is > 0 and < 0.01f
        ? "<0.01"
        : amount.ToString("#,0.##", CultureInfo.InvariantCulture);

    private static string DescribeReward(CompletionXpReward? reward,
                                         IReadOnlyCollection<CategoryResponses.Category> categories)
        => reward is null
            ? "None"
            : $"+{FormatXp(reward.Amount)} context XP" +
              (reward.CategoryId is { } id ? $" · +{FormatXp(reward.Amount)} {CategoryName(id, categories)} XP" : "");

    private static string DescribeRole(DiscordBindings? bindings)
        => bindings is null ? "None" : $"<@&{bindings.RoleId}>";

    private static string DescribeGroups(PrerequisiteGroup[]? groups)
        => groups is { Length: > 0 }
            ? string.Join("; ", groups.Select(x =>
                $"{x.RequiredCount} of [{string.Join(", ", x.AchievementIds)}]"))
            : "None";
}