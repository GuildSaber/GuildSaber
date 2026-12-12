using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http;
using GuildSaber.Common.Result;
using GuildSaber.DiscordBot.Core.AutocompleteHandlers;

namespace GuildSaber.DiscordBot.Commands.ScoringTeam;

public partial class ScoringTeamModuleSlash
{
    [ComponentInteraction("scoring:*")]
    [SlashCommand("scoring", "Open the scoring team menu")]
    public async Task ScoringTeamMenu([Autocomplete<ContextAutocompleteHandler>] ContextId contextId)
    {
        await DeferAsync(ephemeral: true);
        if (await GetReviewGuildAsync(contextId) is not { } guild) return;
        var pendingCount = (await Client.Value.Scores.GetReviewsAsync(
            contextId, ScoreVerdictRequests.ReviewStatus.Pending, pageSize: 1).Unwrap()).TotalCount;

        var component = new ComponentBuilderV2()
            .WithContainer(container => container
                .WithAccentColor(Color.Gold)
                .WithSection(header => header
                    .WithTextDisplay("### Welcome to the Scoring Team Menu!")
                    .WithAccessory(new ThumbnailBuilder()
                        .WithMedia(Client.Value.Guilds.GetLogoUrl(guild.Id).ToString())))
                .WithSeparator()
                .WithSection(content => content.WithTextDisplay(
                        pendingCount == 0
                            ? $"**No scores** to review today! {EmojiSettings.Value.Congrats}"
                            : $"There are **{pendingCount} scores** to review today {EmojiSettings.Value.NeedConfirmation}")
                    .WithAccessory(new ButtonBuilder()
                        .WithLabel("Review scores")
                        .WithCustomId($"scoring_admin_conf:{contextId},1")
                        .WithStyle(ButtonStyle.Success)
                        .WithDisabled(pendingCount == 0))))
            .WithActionRow(actionRow => actionRow
                .WithButton(new ButtonBuilder()
                    .WithLabel("See previous reviews")
                    .WithCustomId($"scoring_admin_conf_reviewed:{contextId},1")
                    .WithStyle(ButtonStyle.Secondary)))
            .Build();

        await UpdateScoringMenuAsync(component);
    }

    private Task UpdateScoringMenuAsync(MessageComponent component)
        => ModifyOriginalResponseAsync(x =>
        {
            x.Flags = MessageFlags.ComponentsV2;
            x.Components = component;
            x.AllowedMentions = AllowedMentions.None;
        });
}