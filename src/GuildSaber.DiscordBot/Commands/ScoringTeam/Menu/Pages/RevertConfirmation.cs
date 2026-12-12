using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http;
using GuildSaber.Api.Features.Scores.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.DiscordBot.Core.Extensions;
using GuildSaber.DiscordBot.Settings;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;
using static GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http.ScoreVerdictRequests;

namespace GuildSaber.DiscordBot.Commands.ScoringTeam;

public partial class ScoringTeamModuleSlash
{
    [ComponentInteraction("scoring_admin_conf_reviewed:*,*")]
    public async Task UpdateCurrentMessageToReviewedAdminConfirmationPagedMenu(ContextId contextId, int page)
    {
        if (!Context.Interaction.HasResponded) await DeferAsync(ephemeral: true);
        if (await GetReviewGuildAsync(contextId) is null) return;
        var categories = await Cache.GetContextCategoriesAsync(contextId, Client.Value);

        var reviewedScores = await Client.Value.Scores
            .GetReviewsAsync(contextId, ReviewStatus.Reviewed, page, pageSize: 3).Unwrap();

        var component = (await ScoringTeamMenuView
                .BuildComponent(contextId, reviewedScores.Data, categories, EmojiSettings, Client.Value, Cache))
            .WithActionRow(x => x
                .WithButton(label: "Back to menu", customId: $"scoring:{contextId}", style: ButtonStyle.Secondary)
                .WithButton(
                    label: "Prev",
                    disabled: !reviewedScores.HasPreviousPage,
                    customId: $"scoring_admin_conf_reviewed:{contextId},{reviewedScores.Page - 1}",
                    style: ButtonStyle.Primary)
                .WithButton(
                    label:
                    $"Next ({(reviewedScores.Page - 1) * reviewedScores.PageSize}/{reviewedScores.TotalCount} scores)",
                    disabled: !reviewedScores.HasNextPage,
                    customId: $"scoring_admin_conf_reviewed:{contextId},{reviewedScores.Page + 1}",
                    style: ButtonStyle.Primary))
            .Build();

        await UpdateScoringMenuAsync(component);
    }

    [ComponentInteraction("scoring-team-menu:score:revert:*,*")]
    public async Task RevertScore(ContextId contextId, ScoreId id)
    {
        await DeferAsync(ephemeral: true);
        if (await GetReviewGuildAsync(contextId) is not { } guild) return;
        if (!await Client.Value.Scores.RemoveVerdictAsync(guild.Id, id).Unwrap())
        {
            await UpdateCurrentMessageToReviewedAdminConfirmationPagedMenu(contextId, page: 1);
            await Context.Interaction.FollowupAsync(":x: Data was stale (or already handled), refreshing to page 1.",
                ephemeral: true);
            return;
        }

        await UpdateCurrentMessageToReviewedAdminConfirmationPagedMenu(contextId, page: 1);
        await Context.Interaction.FollowupAsync(
            ":white_check_mark: Guild verdict removed. The score is being recalculated.", ephemeral: true);
    }
}

file static class ScoringTeamMenuView
{
    public static async Task<ComponentBuilderV2> BuildComponent(
        ContextId contextId,
        ScoreVerdictResponses.ScoreReview[] reviewedScores,
        CategoryResponses.Category[] categories,
        IOptions<EmojiSettings> emojiSettings,
        GuildSaberClient client,
        HybridCache cache)
    {
        var builder = new ComponentBuilderV2();

        if (reviewedScores.Length == 0)
            return builder.WithTextDisplay("No reviewed scores found.");

        foreach (var (data, verdict) in reviewedScores)
        {
            var (player, scoreStatistics) = await (
                cache.GetPlayerByIdAsync(data.RankedScore.PlayerId, client).AsTask(),
                client.Scores.GetStatisticsAsync(data.RankedScore.Score.Id).Unwrap()
            ).WhenAll();

            if (player is null)
                throw new InvalidOperationException("Player not found.");

            var blScoreId = (data.RankedScore.Score as ScoreResponses.Score.BeatLeaderScore)?.BeatLeaderScoreId;
            builder.WithContainer(data.RankedMap.ToContainerBuilder([], categories, emojiSettings,
                    data.RankedScore.Score.SongDifficultyId)
                .WithSeparator()
                .WithSection(data.RankedScore.ToSection(player, data.RankedMap, scoreStatistics,
                    verdict, emojiSettings))
                .WithActionRow(y => y
                    .WithButton(
                        label: "Reopen score",
                        customId: $"scoring-team-menu:score:revert:{contextId},{data.RankedScore.Score.Id}",
                        style: ButtonStyle.Danger)
                    .WithButton(
                        label: "View Replay",
                        url: $"https://replay.beatleader.com/?scoreId={blScoreId}",
                        disabled: blScoreId is null,
                        style: ButtonStyle.Link)));
        }

        return builder;
    }
}