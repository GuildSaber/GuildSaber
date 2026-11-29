using System;
using System.Collections.Immutable;
using GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;
using GuildSaber.Mod.Helpers;
using UnityEngine;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Mod.Features.PlayerCard;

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