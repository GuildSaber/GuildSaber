using System;
using System.Collections.Immutable;
using System.Linq;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;
using GuildSaber.Mod.Helpers;
using UnityEngine;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Mod.Features.PlayerCard;

public abstract record PlayerCardNextCheckpoint(string Caption, string? Prerequisites)
{
    public sealed record Text(string Caption, string? Prerequisites = null)
        : PlayerCardNextCheckpoint(Caption, Prerequisites);

    public sealed record XpBar(
        string Caption,
        CheckpointXpRange Range,
        string BalanceName,
        PlayerCardXpChange Change,
        string? Prerequisites) : PlayerCardNextCheckpoint(Caption, Prerequisites);

    internal static PlayerCardNextCheckpoint? Create(LineProgress? line, CategoryResponses.Category[] categories,
                                                     PlayerCardXpChange xpChange)
    {
        if (line?.Next is CheckpointProgress.Hidden)
            return new Text("Next · Hidden checkpoint");
        if (line?.Next is not CheckpointProgress.Visible next)
            return null;

        var name = next.Achievement.Info.Name;
        var prerequisites = next.GetPrerequisiteHint();
        switch (next.Requirement)
        {
            case RequirementProgress.XpThreshold xp:
                var balance = xp.RequiredXpCategoryId is { } categoryId
                    ? (categories.Where(x => x.Id == categoryId)
                           .Select(x => x.Info.Name).FirstOrDefault()
                       ?? $"Category #{categoryId}") + " XP"
                    : "total XP";
                return CheckpointXpRange.Create(xp, line.NextXpStart) is { } range
                    ? new XpBar($"Next · {name}", range, balance, xpChange, prerequisites)
                    : new Text($"Next · {name} · {(float)xp.RequiredXp:#,0.##} {balance} reached", prerequisites);
            case RequirementProgress.Pass pass when pass.PassCount < pass.RequiredPassCount:
                var remaining = pass.RequiredPassCount - pass.PassCount;
                return new Text($"{remaining:N0} {(remaining == 1 ? "pass" : "passes")} to {name}",
                    Prerequisites: prerequisites);
            case RequirementProgress.Pass:
                return new Text($"Next · {name} · Pass requirement met",
                    Prerequisites: prerequisites);
            default:
                return new Text($"Next · {name}", Prerequisites: prerequisites);
        }
    }
}

public readonly record struct PlayerCardProgress(
    ImmutableArray<PlayerCardProfileItem> Items,
    (double Average, double Equilibrium)? CategorySummary);

public readonly record struct PlayerCardProfileItem(string Name, string Value, Color Color)
{
    internal static PlayerCardProfileItem Create(ProfileItemProgress item) => item switch
    {
        ProfileItemProgress.Line(var line) => new PlayerCardProfileItem(line.Name,
            line.GetCurrentCheckpointName() ?? "Unstarted",
            line.Current is CheckpointProgress.Visible current
                ? Color.FromArgb(current.Achievement.Info.Color)
                : Color.white),
        ProfileItemProgress.Achievement(CheckpointProgress.Visible checkpoint) => new PlayerCardProfileItem(
            checkpoint.Achievement.Info.Name,
            checkpoint.Requirement is RequirementProgress.Pass pass
                ? $"{(checkpoint.IsEarned ? "✓ " : "")}{pass.PassCount:N0}/{pass.TotalMapCount:N0} maps"
                : checkpoint.IsEarned
                    ? "Earned"
                    : "In progress",
            checkpoint.IsEarned ? Color.FromArgb(checkpoint.Achievement.Info.Color) : Color.white),
        _ => throw new ArgumentOutOfRangeException(nameof(item))
    };
}