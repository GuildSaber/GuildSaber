using System.Diagnostics;
using System.Text;
using CSharpFunctionalExtensions;
using Discord;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http;
using GuildSaber.Api.Features.Players.Http;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Features.RankedScores.Http;
using GuildSaber.Api.Features.Scores.Http;
using GuildSaber.Database.Models.StrongTypes;
using GuildSaber.DiscordBot.Settings;
using Microsoft.Extensions.Options;

namespace GuildSaber.DiscordBot.Core.Extensions;

public static class RankedScoreExtensions
{
    extension(RankedScoreResponses.RankedScore self)
    {
        public SectionBuilder ToSection(
            PlayerResponses.Player player,
            RankedMapResponses.RankedMap rankedMap,
            ScoreResponses.ScoreStatistics? scoreStatistic,
            ScoreVerdictResponses.ScoreVerdict? verdict,
            IOptions<EmojiSettings> emojiSettings)
        {
            var builder = new SectionBuilder();
            var stringBuilder = new StringBuilder();

            var score = self.Score;
            stringBuilder.Append(verdict?.Decision switch
            {
                ScoreVerdictDecision.Accepted => emojiSettings.Value.Confirmed,
                ScoreVerdictDecision.Refused => emojiSettings.Value.Refused,
                null => ":hourglass: ",
                _ => throw new UnreachableException()
            }).Append(Accuracy.From(
                    BaseScore.CreateUnsafe(score.BaseScore).Value,
                    MaxScore.CreateUnsafe(rankedMap.Versions
                        .First(x => x.Difficulty.Id == score.SongDifficultyId)
                        .Difficulty.Stats.MaxScore).Value)
                .Match(accuracy => ((double)accuracy).ToString("N1"), _ => "N/A")).Append("% ");

            if (self.PrevScore is { } prevScore)
            {
                var diff = score.BaseScore - prevScore.BaseScore;
                stringBuilder.Append(" (").Append(diff >= 0 ? "+" : "").Append(diff.ToString("N0"))
                    .AppendLine(") ");
            }

            stringBuilder.AppendLine(TimestampTag
                .FormatFromDateTimeOffset(score.SetAt, TimestampTagStyles.ShortDateTime));

            if (verdict is not null)
            {
                stringBuilder.Append("Reviewed: ");
                stringBuilder.AppendLine(TimestampTag
                    .FormatFromDateTimeOffset(verdict.DecidedAt, TimestampTagStyles.ShortDateTime));
            }

            var mods = score.Modifiers;
            if (mods != RankedMapRequests.EModifiers.None)
                stringBuilder.Append("Mods: **").Append(mods.ToModifiersString()).AppendLine("**");

            if (score.IsFullCombo)
                stringBuilder.AppendLine("**FC**");
            else
                stringBuilder.Append("Misses: **").Append(score.MissedNotes).AppendLine("**");

            if (scoreStatistic is null)
                stringBuilder.AppendLine("> No other stats available for this score.");
            else if (scoreStatistic.WinTracker.PauseStatistics is { PauseCount: > 0 } pauses)
                stringBuilder.Append(
                    $"Pause duration: **{pauses.TotalPauseDuration:N1}sec**" +
                    $" in **{pauses.PauseCount}** pauses");

            builder.WithTextDisplay(
                    $"### [{player.PlayerInfo.Username}](https://beatleader.com/u/{player.PlayerLinkedAccounts.BeatLeaderId})\n{stringBuilder}")
                .WithAccessory(new ThumbnailBuilder().WithMedia(player.PlayerInfo.AvatarUrl));

            return builder;
        }
    }
}