using System.Diagnostics;
using System.Text;
using CSharpFunctionalExtensions;
using Discord;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Features.RankedScores.Http;
using GuildSaber.Api.Features.Scores.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Database.Models.StrongTypes;
using GuildSaber.DiscordBot.Settings;
using Microsoft.Extensions.Options;
using ERankedScoreType = GuildSaber.Api.Features.RankedScores.Http.RankedScoreRequests.ERankedScoreType;

namespace GuildSaber.DiscordBot.Core.Extensions;

public static class RankedMapExtensions
{
    internal static RankedMapResponses.MapVersion? SelectVersion(
        RankedMapResponses.MapVersion[] versions, RankedScoreResponses.RankedScore[] scores,
        string? search, long? reviewedDifficultyId)
    {
        if (reviewedDifficultyId is { } id)
            return versions.FirstOrDefault(x => x.Difficulty.Id == id);

        // A map can match the search on a different version than the player's latest score.
        return versions.OrderByDescending(x => MatchesSearch(x.Song, search))
            .ThenByDescending(x => scores.Where(s => s.Score.SongDifficultyId == x.Difficulty.Id)
                .MaxBy(s => s.Score.SetAt)?.Score.SetAt)
            .ThenBy(x => x.Order)
            .FirstOrDefault();
    }

    private static bool MatchesSearch(RankedMapResponses.Song song, string? search)
        => search switch
        {
            null or "" => true,
            { Length: SongHash.ExactLength } => string.Equals(song.Hash, search, StringComparison.OrdinalIgnoreCase),
            { Length: <= BeatSaverKey.BsrPrefixLength + BeatSaverKey.MaxLength }
                when search.StartsWith("!bsr ", StringComparison.Ordinal)
                => string.Equals(song.Key?.ToBsrKey(), search, StringComparison.OrdinalIgnoreCase),
            _ => song.Info.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                 || song.Info.AuthorName.Contains(search, StringComparison.OrdinalIgnoreCase)
                 || song.Info.MapperName.Contains(search, StringComparison.OrdinalIgnoreCase)
                 || song.Key?.ToString().Contains(search, StringComparison.OrdinalIgnoreCase) is true
        };

    internal static bool MatchesScoreType(RankedScoreResponses.RankedScore score, ERankedScoreType types)
        => types == ERankedScoreType.None || types.HasFlag(score switch
        {
            RankedScoreResponses.RankedScore.AcceptedRankedScore => ERankedScoreType.Accepted,
            RankedScoreResponses.RankedScore.ValidRankedScore => ERankedScoreType.Valid,
            RankedScoreResponses.RankedScore.InvalidRankedScore => ERankedScoreType.Invalid,
            RankedScoreResponses.RankedScore.RefusedRankedScore => ERankedScoreType.Refused,
            RankedScoreResponses.RankedScore.PendingRankedScore => ERankedScoreType.Pending,
            _ => throw new UnreachableException()
        });

    extension(RankedMapResponses.RankedMap self)
    {
        public ContainerBuilder ToContainerBuilder(
            RankedScoreResponses.RankedScore[] rankedScores,
            CategoryResponses.Category[] categories,
            IOptions<EmojiSettings> emojiSettings, long? reviewedDifficultyId = null,
            RankedMapRequests.Filters filters = default)
        {
            // Three pending reviews already use Discord's 40 components. Show the version played,
            // so extra versions neither overflow the page nor use another difficulty's maximum score.
            if (filters.RankedScoreTypes != ERankedScoreType.None)
                rankedScores = rankedScores.Where(x => MatchesScoreType(x, filters.RankedScoreTypes)).ToArray();

            var version = SelectVersion(self.Versions, rankedScores, filters.Search, reviewedDifficultyId);
            if (version is null)
                return new ContainerBuilder().WithTextDisplay($"This version of ranked map #{self.Id} is unavailable.");

            var song = version.Song;
            var mapContainerBuilder = new ContainerBuilder()
                .WithAccentColor(Color.FromDifficulty(version.Difficulty.Difficulty));

            var sb = new StringBuilder()
                .Append("**[").Append(song.Info.BeatSaverName.Truncate(160)).Append("](https://beatsaver.com/maps/")
                .Append(song.Key).Append(")**")
                .Append(" (").Append(song.Key is { } key ? key.ToBsrKey() : "no !bsr").Append(")\n")
                .Append("Mapper(s): ").AppendLine(song.Info.MapperName.Truncate(100))
                .Append("Difficulty: ").Append(version.Difficulty.Difficulty.ToString())
                .Append(", ").AppendLine(version.Difficulty.GameMode)
                .AppendLine();

            sb.Append("⭐: ").Append(self.Rating.DiffStar.ToString("0.00")).Append(" | ");
            sb.Append("✨: ").Append(self.Rating.AccStar.ToString("0.00"));

            if (self.Requirements.MinAccuracy is { } minAcc)
                sb.Append(" (Acc ≥ ").Append(minAcc.ToString("0.##")).Append("%)");

            sb.AppendLine();

            if (self.CategoryIds.Length != 0)
            {
                sb.Append("Categories: ");
                var categoryNames = self.CategoryIds
                    .Select(id => categories.TryFirst(c => c.Id == id)
                        .Match(x => x.Info.Name, () => "Unknown"))
                    .ToArray();
                sb.Append(string.Join(", ", categoryNames).Truncate(180));
            }

            sb.AppendLine()
                .Append("NJS: ").Append(version.Difficulty.Stats.NJS.ToString("0.##")).Append(" | ")
                .Append("Length: ")
                .Append(TimeSpan.FromSeconds(version.Song.Stats.DurationSec) switch
                {
                    { Hours: > 0 } ts => ts.ToString(@"hh\:mm\:ss"),
                    var ts => ts.ToString(@"mm\:ss")
                }).Append(" | ")
                .Append("BPM: ").Append(version.Song.Stats.BPM.ToString("0.##"))
                .AppendLine();

            if (self.Requirements.ProhibitedModifiers != RankedMapRequests.EModifiers.ProhibitedDefaults)
                sb.AppendLine()
                    .Append("Prohibited Modifiers: ")
                    .Append(self.Requirements.ProhibitedModifiers);

            if (self.Requirements.MandatoryModifiers != RankedMapRequests.EModifiers.None)
                sb.AppendLine()
                    .Append("Mandatory Modifiers: ")
                    .Append(self.Requirements.MandatoryModifiers);

            if (self.Requirements.NeedConfirmation
                || self.Requirements.MaxPauseDurationSec is not null
                || self.Requirements.NeedFullCombo)
            {
                sb.AppendLine()
                    .Append("Requirements: ");

                if (self.Requirements.NeedFullCombo)
                    sb.Append("***FC***, ");

                if (self.Requirements.MaxPauseDurationSec is { } pauseSecs)
                    sb.Append("⏸️ ≤ ").Append(pauseSecs.ToString("0.##")).Append("s, ");

                if (self.Requirements.NeedConfirmation)
                    sb.Append(emojiSettings.Value.NeedConfirmation).Append(", ");

                // Remove last ", "
                sb.Length -= 2;
            }

            mapContainerBuilder.WithSection(section => section.WithTextDisplay(sb.ToString())
                .WithAccessory(new ThumbnailBuilder().WithMedia($"https://cfcdn.beatsaver.com/{song.Hash}.jpg")));

            sb.Clear();
            foreach (var rankedScore in rankedScores.Where(x => x.Score.SongDifficultyId == version.Difficulty.Id)
                         .OrderByDescending(x => x.Score.SetAt).DistinctBy(x => x.Score.Id).Take(2))
            {
                var score = rankedScore.Score;
                sb.Append(rankedScore switch
                {
                    RankedScoreResponses.RankedScore.InvalidRankedScore => ":x: ",
                    RankedScoreResponses.RankedScore.PendingRankedScore => ":hourglass: ",
                    RankedScoreResponses.RankedScore.AcceptedRankedScore => emojiSettings.Value.Confirmed,
                    RankedScoreResponses.RankedScore.RefusedRankedScore => emojiSettings.Value.Refused,
                    RankedScoreResponses.RankedScore.ValidRankedScore => ":white_check_mark: ",
                    _ => string.Empty
                }).Append(Accuracy.From(
                        BaseScore.CreateUnsafe(score.BaseScore).Value,
                        MaxScore.CreateUnsafe(version.Difficulty.Stats.MaxScore).Value)
                    .Match(accuracy => ((double)accuracy).ToString("N1"), _ => "N/A")).Append("% ");

                if (rankedScore.PrevScore is { } prevScore)
                {
                    var diff = score.BaseScore - prevScore.BaseScore;
                    sb.Append(" (").Append(diff >= 0 ? "+" : "").Append(diff.ToString("N0")).Append(") ");
                }

                if (rankedScore.Score.Modifiers != RankedMapRequests.EModifiers.None)
                    sb.Append(" | Mods: ").Append(rankedScore.Score.Modifiers).Append(' ');

                sb.Append(TimestampTag.FormatFromDateTimeOffset(score.SetAt, TimestampTagStyles.ShortDateTime))
                    .AppendLine(score is ScoreResponses.Score.BeatLeaderScore
                    {
                        BeatLeaderScoreId: { } blScoreId
                    }
                        ? $" [Replay](https://replay.beatleader.com/?scoreId={blScoreId})"
                        : null);
            }

            if (sb.Length > 0) mapContainerBuilder.WithSeparator().WithTextDisplay(sb.ToString());
            return mapContainerBuilder;
        }
    }
}