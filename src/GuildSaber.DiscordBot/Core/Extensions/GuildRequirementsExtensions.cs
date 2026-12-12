using System.Globalization;
using static GuildSaber.Api.Features.Guilds.Http.GuildResponses;

namespace GuildSaber.DiscordBot.Core.Extensions;

internal static class GuildRequirementsExtensions
{
    extension(GuildRequirements rules)
    {
        public string AdmissionMode => rules.RequireSubmission ? "Application required" : "Open";

        public string? RankLimit => (rules.MaxRank, rules.MinRank) switch
        {
            (null, null) => null,
            (null, { } worst) => $"Top {worst}",
            ({ } best, null) => $"Rank #{best} or worse",
            ({ } best, { } worst) => $"Ranks #{best}–#{worst}"
        };

        public string? PerformanceLimit => (rules.MinPP, rules.MaxPP) switch
        {
            (null, null) => null,
            (null, { } max) => $"Up to {max} PP",
            ({ } min, null) => $"At least {min} PP",
            ({ } min, { } max) => $"{min}–{max} PP"
        };

        public string? PlayLimit => rules.MinPlayCount switch
        {
            1 => "At least 1 play",
            > 1 => $"At least {rules.MinPlayCount} plays",
            _ => null
        };

        // Six decimal places retain second precision when editing existing API limits.
        public string? MinimumDays => rules.AccountAgeUnix is { } seconds && seconds > 0
            ? (seconds / (decimal)TimeSpan.SecondsPerDay).ToString("0.######", CultureInfo.InvariantCulture)
            : null;

        public string? AgeLimit => rules.MinimumDays is { } days ? $"{days}+ days since first score" : null;
    }
}