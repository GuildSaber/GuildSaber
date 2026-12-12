using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http;
using GuildSaber.Api.Features.RankedScores.Http;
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
    [ComponentInteraction("scoring_admin_conf:*,*")]
    public async Task UpdateCurrentMessageToAdminConfirmationPagedMenu(ContextId contextId, int page)
    {
        if (!Context.Interaction.HasResponded) await DeferAsync(ephemeral: true);
        if (await GetReviewGuildAsync(contextId) is null) return;
        var categories = await Cache.GetContextCategoriesAsync(contextId, Client.Value);

        var pendingScores = await Client.Value.Scores
            .GetReviewsAsync(contextId, ReviewStatus.Pending, page, pageSize: 3).Unwrap();

        var component = (await ScoringTeamMenuView
                .BuildComponent(contextId, pendingScores.Data, categories, EmojiSettings, Client.Value, Cache))
            .WithActionRow(x => x
                .WithButton(label: "Back to menu", customId: $"scoring:{contextId}", style: ButtonStyle.Secondary)
                .WithButton(
                    label: "Prev",
                    disabled: !pendingScores.HasPreviousPage,
                    customId: $"scoring_admin_conf:{contextId},{pendingScores.Page - 1}",
                    style: ButtonStyle.Primary)
                .WithButton(
                    label:
                    $"Next ({(pendingScores.Page - 1) * pendingScores.PageSize}/{pendingScores.TotalCount} scores)",
                    disabled: !pendingScores.HasNextPage,
                    customId: $"scoring_admin_conf:{contextId},{pendingScores.Page + 1}",
                    style: ButtonStyle.Primary))
            .Build();

        await UpdateScoringMenuAsync(component);
    }

    [ComponentInteraction("scoring-team-menu:score:accept:*,*")]
    public Task AcceptScore(ContextId contextId, ScoreId id)
        => AcceptOrDenyScore(ScoreVerdictDecision.Accepted, contextId, id);

    [ComponentInteraction("scoring-team-menu:score:refuse:*,*")]
    public Task RefuseScore(ContextId contextId, ScoreId id)
        => AcceptOrDenyScore(ScoreVerdictDecision.Refused, contextId, id);

    public async Task AcceptOrDenyScore(ScoreVerdictDecision decision, ContextId contextId, ScoreId id)
    {
        await DeferAsync(ephemeral: true);
        if (await GetReviewGuildAsync(contextId) is not { } guild) return;
        if (!await Client.Value.Scores.SetVerdictAsync(guild.Id, id, decision, createOnly: true).Unwrap())
        {
            await UpdateCurrentMessageToAdminConfirmationPagedMenu(contextId, page: 1);
            await Context.Interaction.FollowupAsync(":x: Data was stale (or already handled), refreshing to page 1.",
                ephemeral: true);
            return;
        }

        await UpdateCurrentMessageToAdminConfirmationPagedMenu(contextId, page: 1);
        var feedChannelId = decision is ScoreVerdictDecision.Accepted
            ? guild.DiscordInfo.ConfirmedScoreFeedChannelId
            : guild.DiscordInfo.RefusedScoreFeedChannelId;

        var channel = feedChannelId is { } channelId
            ? await Context.Client.GetChannelAsync(channelId)
            : await Context.Interaction.GetChannelAsync();
        if (channel is not IMessageChannel feedChannel || channel is not IGuildChannel guildChannel ||
            guildChannel.GuildId != Context.Guild.Id)
        {
            await FollowupAsync("The verdict was saved, but the score feed channel is unavailable.", ephemeral: true);
            return;
        }

        var reviews = await Client.Value.Scores.GetReviewsAsync(contextId, ReviewStatus.Reviewed, scoreId: id).Unwrap();
        if (reviews.Data.FirstOrDefault() is not { Verdict: { } verdict } review
            || verdict.Decision != decision) return;
        var feedMessage = await feedChannel.SendMessageAsync(allowedMentions: AllowedMentions.None,
            components: (await ScoringTeamMenuView
                .MakeScoresComponent(review.Entry, verdict, Client.Value, Cache, EmojiSettings)).Build());
        await Context.Interaction.FollowupAsync(
            $"{(verdict.Decision == ScoreVerdictDecision.Accepted ? EmojiSettings.Value.Confirmed : EmojiSettings.Value.Refused)} {feedMessage.Link}",
            ephemeral: true);
    }
}

file static class ScoringTeamMenuView
{
    public static async Task<ComponentBuilderV2> MakeScoresComponent(
        RankedScoreResponses.RankedScoreWithRankedMap data, ScoreVerdictResponses.ScoreVerdict verdict,
        GuildSaberClient client, HybridCache cache,
        IOptions<EmojiSettings> emojiSettings)
    {
        var (rankedScore, rankedMap) = data;
        var (player, scoreStatistics) = await (
            cache.GetPlayerByIdAsync(rankedScore.PlayerId, client).AsTask(),
            client.Scores.GetStatisticsAsync(rankedScore.Score.Id).Unwrap()
        ).WhenAll();

        if (player is null)
            throw new InvalidOperationException("Player not found.");

        var categories = await cache.GetContextCategoriesAsync(new ContextId(rankedMap.ContextId), client);
        var blScoreId = (rankedScore.Score as ScoreResponses.Score.BeatLeaderScore)?.BeatLeaderScoreId;

        return new ComponentBuilderV2()
            .WithContainer(rankedMap.ToContainerBuilder([], categories, emojiSettings,
                rankedScore.Score.SongDifficultyId))
            .WithSection(rankedScore.ToSection(player, rankedMap, scoreStatistics, verdict, emojiSettings))
            .WithActionRow(x => x.WithButton(
                label: "View Replay",
                url: $"https://replay.beatleader.com/?scoreId={blScoreId}",
                disabled: blScoreId is null,
                style: ButtonStyle.Link));
    }

    public static async Task<ComponentBuilderV2> BuildComponent(
        ContextId contextId,
        ScoreVerdictResponses.ScoreReview[] pendingScores,
        CategoryResponses.Category[] categories,
        IOptions<EmojiSettings> emojiSettings,
        GuildSaberClient client,
        HybridCache cache)
    {
        var builder = new ComponentBuilderV2();

        if (pendingScores.Length == 0)
            return builder.WithTextDisplay("No pending scores found.");

        foreach (var (data, verdict) in pendingScores)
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
                        label: "Accept",
                        customId: $"scoring-team-menu:score:accept:{contextId},{data.RankedScore.Score.Id}",
                        style: ButtonStyle.Success)
                    .WithButton(
                        label: "Refuse",
                        customId: $"scoring-team-menu:score:refuse:{contextId},{data.RankedScore.Score.Id}",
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