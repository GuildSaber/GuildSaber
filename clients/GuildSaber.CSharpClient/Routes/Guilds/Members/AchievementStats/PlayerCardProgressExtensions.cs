using System.Globalization;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;

public static class PlayerCardProgressExtensions
{
    public static ProfileItemProgress[] GetCardItems(this MemberAchievementProgress progress)
        => progress.ProfileItems
            .Where(item => item is not ProfileItemProgress.Line line || line.Progress.Id != progress.MainLine?.Id)
            .Where(item => item is not ProfileItemProgress.Achievement { Checkpoint: CheckpointProgress.Hidden })
            .ToArray();

    public static string? GetCurrentCheckpointName(this LineProgress line) => line.Current switch
    {
        CheckpointProgress.Visible current => current.Achievement.Info.Name,
        CheckpointProgress.Hidden => "Hidden checkpoint",
        _ => null
    };

    public static string? GetPrerequisiteHint(this CheckpointProgress.Visible checkpoint)
    {
        var groups = checkpoint.UnsatisfiedPrerequisiteGroups;
        if (groups is not [var first, ..])
            return null;

        var needed = first.RequiredCount - first.EarnedCount;
        var blocker = first.Achievements is [AchievementReference.Visible(_, var name)]
            ? $"Earn {name}"
            : first.Achievements is [AchievementReference.Hidden]
                ? "Earn a hidden prerequisite"
                : $"Earn {needed} of {first.Achievements.Length} remaining prerequisites";
        if (groups.Length > 1)
            blocker += $" · +{groups.Length - 1} groups";

        return blocker;
    }

    /// <summary>Summarizes legacy category levels when each category has one matching level line on the card.</summary>
    public static (double Average, double Equilibrium)? GetCategorySummary(
        this ProfileItemProgress[] items, string[] categoryNames)
    {
        if (categoryNames.Length < 2 ||
            categoryNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != categoryNames.Length)
            return null;

        var lines = items.OfType<ProfileItemProgress.Line>()
            .ToLookup(item => item.Progress.Name, StringComparer.OrdinalIgnoreCase);
        var levels = new double[categoryNames.Length];
        for (var index = 0; index < categoryNames.Length; index++)
        {
            if (lines[categoryNames[index]].ToArray() is not [var item] ||
                (item.Progress.Current ?? item.Progress.Next) is not CheckpointProgress.Visible
                {
                    Achievement.Info.Name: var name
                } ||
                !name.StartsWith("Lvl ", StringComparison.OrdinalIgnoreCase) ||
                !uint.TryParse(name.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var level))
                return null;

            if (item.Progress.Current is not null)
                levels[index] = level;
        }

        var average = levels.Average();
        var deviation = Math.Sqrt(levels.Sum(level => Math.Pow(level - average, 2)) / (levels.Length - 1));
        return (average, average == 0 ? 100 : Math.Max(0, 100 - deviation * 100 / average));
    }
}