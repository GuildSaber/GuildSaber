using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Helpers;
using GuildSaber.CSharpClient;
using GuildSaber.DiscordBot.Core.AutocompleteHandlers;
using GuildSaber.DiscordBot.Core.Extensions;
using GuildSaber.DiscordBot.Settings;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;
using static GuildSaber.Api.Features.Guilds.Contexts.Categories.Http.CategoryResponses;

namespace GuildSaber.DiscordBot.Commands.Users;

public partial class UserModuleSlash
{
    [SlashCommand("search", "Search ranked maps on the context by a query")]
    public async Task Search(
        [Autocomplete<ContextAutocompleteHandler>] ContextId contextId,
        [Summary("Search", "The search term to find ranked maps")] string search,
        [Summary("Category", "The category to filter by"), Autocomplete<CategoryAutocompleteHandler>] int? categoryId =
            null,
        [Summary("Need_Confirmation",
            "Whether to filter ranked maps by whether they require confirmation for ranked scores")]
        bool? needConfirmation = null,
        [Summary("Page", "Page number for pagination")] int page = 1,
        [Summary("Visibility")] EDisplayChoice displayChoice = EDisplayChoice.Visible
    ) => await RespondAsync(ephemeral: displayChoice.ToEphemeral(), allowedMentions: AllowedMentions.None,
        components: (await SearchCommand
            .GetRankedMapsComponentAsync(
                await GetGuildIdAsync(), contextId, new RankedMapRequests.Filters(Search: search.Trim(),
                    CategoryIds: categoryId is null ? null : [categoryId.Value],
                    MatchAnyCategory: true, NeedConfirmation: needConfirmation),
                page, Client.Value, Cache, EmojiSettings))
        .Build());

    [ComponentInteraction("search_*_*_*_*_*")]
    public async Task Search(ContextId contextId, CategoryId categoryId, int page, int needConfirmation, string search)
    {
        var component = (await SearchCommand.GetRankedMapsComponentAsync
            (await GetGuildIdAsync(), contextId, new RankedMapRequests.Filters(Search: search,
                    CategoryIds: categoryId is { Value: 0 } ? null : [categoryId],
                    MatchAnyCategory: true,
                    NeedConfirmation: needConfirmation switch
                    {
                        0 => false,
                        1 => true,
                        _ => null
                    }),
                page, Client.Value, Cache, EmojiSettings))
            .Build();

        await ((SocketMessageComponent)Context.Interaction).UpdateAsync(msg =>
        {
            msg.Components = component;
            msg.AllowedMentions = AllowedMentions.None;
        });
    }
}

file static class SearchCommand
{
    public static async Task<ComponentBuilderV2> GetRankedMapsComponentAsync(
        GuildId guildId, ContextId contextId, RankedMapRequests.Filters requestFilters,
        int page, GuildSaberClient client, HybridCache cache,
        IOptions<EmojiSettings> emojiSettings)
    {
        var pageOption = new PaginatedRequestOptions<RankedMapRequests.ERankedMapSorter>
        {
            Page = Math.Max(1, page),
            PageSize = 3,
            MaxPage = int.MaxValue,
            Order = EOrder.Desc,
            SortBy = RankedMapRequests.ERankedMapSorter.Name
        };

        var (categories, rankedMapsWithScores) = await (
                cache.GetGuildCategoriesAsync(guildId, client).AsTask(),
                client.RankedMaps.GetWithScoresAtMeAsync(contextId, requestFilters, pageOption))
            .WhenAll();

        return !rankedMapsWithScores.TryGetValue(out var pagedRankedMapsWithScores, out var error)
            ? new ComponentBuilderV2().WithTextDisplay($"Error fetching ranked maps: {error}")
            : BuildSearchComponent(pagedRankedMapsWithScores, categories, contextId, requestFilters, emojiSettings);
    }

    private static ComponentBuilderV2 BuildSearchComponent(
        in PagedList<RankedMapResponses.RankedMapWithScores> pagedRankedMapsWithScores,
        Category[] categories,
        int contextId,
        RankedMapRequests.Filters requestFilters,
        IOptions<EmojiSettings> emojiSettings)
    {
        var builder = new ComponentBuilderV2();
        var needConfirmationText = requestFilters.NeedConfirmation switch
        {
            true => " that require confirmation",
            false => " that don't require confirmation",
            null => string.Empty
        };

        var category = requestFilters.CategoryIds?.FirstOrDefault() ?? 0;
        var categoryName = categories.FirstOrDefault(c => c.Id == category && c.ContextId == contextId).Info.Name;
        if (category != 0 && categoryName is null)
            return builder.WithTextDisplay("This category is unavailable. Run /search and choose another category.");

        var query = $" for '{requestFilters.Search?.Truncate(100)}'" +
                    (categoryName is null ? "" : $" in **{Format.Sanitize(categoryName)}**");
        if (pagedRankedMapsWithScores.Data.Length == 0)
            return builder.WithTextDisplay($"No ranked maps{needConfirmationText} found{query}.\n" +
                                           (pagedRankedMapsWithScores.Page != 1
                                               ? "Try page 1."
                                               : "You can also search by BSR key, mapper name or map hash."));

        foreach (var data in pagedRankedMapsWithScores.Data)
            builder.WithContainer(data.RankedMap
                .ToContainerBuilder(data.RankedScores, categories, emojiSettings, filters: requestFilters)
                .WithSection(section => section.WithTextDisplay(
                        data.RankedMap.Versions.Length > 1
                            ? $"-# {data.RankedMap.Versions.Length} map versions · Open the thread to see the full definition"
                            : "-# View proposals or suggest a change")
                    .WithAccessory(new ButtonBuilder().WithLabel("Open thread")
                        .WithCustomId($"ranking_map_thread:{contextId},{data.RankedMap.ThreadId}")
                        .WithStyle(ButtonStyle.Secondary))));

        var summary = $"Found **{pagedRankedMapsWithScores.TotalCount}** ranked maps{needConfirmationText}{query}.";
        if (pagedRankedMapsWithScores.TotalPages <= 1) return builder.WithTextDisplay(summary);

        var page = pagedRankedMapsWithScores.Page;
        builder.WithTextDisplay($"(Page **{page}**/{pagedRankedMapsWithScores.TotalPages}) {summary}");

        var needConfirmationValue = requestFilters.NeedConfirmation switch
        {
            true => 1,
            false => 0,
            null => 2
        };

        string PageId(int number)
            => $"search_{contextId}_{category}_{number}_{needConfirmationValue}_{requestFilters.Search}";

        var previous = PageId(page - 1);
        var next = PageId(page + 1);
        if (previous.Length > 100 || next.Length > 100)
            return builder.WithTextDisplay(
                "For more results, run /search with the page number or a shorter search term.");

        return builder.WithActionRow(new ActionRowBuilder()
            .WithButton("Previous Page", previous, disabled: !pagedRankedMapsWithScores.HasPreviousPage)
            .WithButton("Next Page", next, disabled: !pagedRankedMapsWithScores.HasNextPage));
    }
}