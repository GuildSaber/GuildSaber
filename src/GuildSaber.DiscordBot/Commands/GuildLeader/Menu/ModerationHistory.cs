using Discord;
using Discord.Interactions;
using GuildSaber.Api.Shared;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberResponses;

namespace GuildSaber.DiscordBot.Commands.GuildLeader;

public partial class GuildLeaderModuleSlash
{
    [ComponentInteraction("guild_history_search")]
    public async Task OpenHistorySearchAsync()
    {
        if (!await CanModerateAsync())
        {
            await RespondAsync("Only guild leaders can view moderation history.", ephemeral: true);
            return;
        }

        await RespondWithModalAsync<MemberSearchModal>("guild_history_find",
            modifyModal: modal => modal.WithTitle("Find a player or moderator"));
    }

    [ModalInteraction("guild_history_find")]
    public Task FindModerationHistoryAsync(MemberSearchModal modal)
        => LoadModerationHistoryAsync(1, "all", modal.Search.Trim());

    [ComponentInteraction("guild_history:*,*")]
    public Task ShowModerationHistoryAsync(int page, string filter) => LoadModerationHistoryAsync(page, filter);

    private async Task LoadModerationHistoryAsync(int page, string filter, string? search = null)
    {
        await DeferAsync(ephemeral: true);
        if (!await CanModerateAsync())
        {
            await ReportRoleErrorAsync("Only guild leaders can view moderation history.");
            return;
        }

        if (!string.IsNullOrEmpty(search))
        {
            filter = $"history_{Context.Interaction.Id}";
            await Cache.SetAsync(SearchKey(filter), search, _roleMenuOptions);
        }
        else if (filter != "all")
        {
            search = await Cache.GetOrCreateAsync<string?>(SearchKey(filter),
                static _ => ValueTask.FromResult<string?>(null));
            if (search is null)
            {
                await ReportRoleErrorAsync("This search expired. Search again to filter the history.");
                filter = "all";
                page = 1;
            }
        }

        // Two full 1,000-character reasons, even with embedded code fences, fit in one Discord message.
        var options = new PaginatedRequestOptions<EHistorySorters>(
            Page: Math.Max(1, page), PageSize: 2, SortBy: EHistorySorters.CreatedAt, Order: EOrder.Desc);
        var guildId = await GetGuildIdAsync();
        var filters = new HistoryFilters(search);
        var result = await Client.Value.Guilds.GetModerationHistoryAsync(guildId, filters, options);
        if (result.TryGetValue(out var current, out _) && current.Page > Math.Max(1, current.TotalPages))
            result = await Client.Value.Guilds.GetModerationHistoryAsync(guildId, filters,
                options with { Page = Math.Max(1, current.TotalPages) });

        if (!result.TryGetValue(out var history, out var error))
        {
            await ReportRoleErrorAsync(error);
            return;
        }

        await UpdateRoleMenuAsync(ModerationHistoryView.Build(history, filter, search));
    }
}

internal static class ModerationHistoryView
{
    public static ComponentBuilderV2 Build(PagedList<ModerationEntry> history, string filter, string? search)
    {
        var page = history.Page;
        var pagination = history.TotalPages > 1 ? $" · Page {page}/{history.TotalPages}" : "";
        var panel = new ContainerBuilder().WithTextDisplay(
            $"### 🛡️ Moderation history · {history.TotalCount}{pagination}");
        if (!string.IsNullOrEmpty(search))
            panel.WithTextDisplay($"-# Player or moderator matching {MemberRolesView.DisplayName(search)}");

        if (history.Data.Length == 0)
            panel.WithTextDisplay(filter == "all" ? "No moderation actions recorded yet." : "No matching actions.");

        foreach (var entry in history.Data)
        {
            var action = entry.Action switch
            {
                EModerationAction.Kick => "Kicked",
                EModerationAction.Ban => "Banned",
                EModerationAction.BanApplicant => "Banned applicant",
                EModerationAction.Unban => "Unbanned",
                _ => throw new ArgumentOutOfRangeException(nameof(entry.Action))
            };
            panel.WithSeparator().WithTextDisplay(
                $"**{action}** {MemberRolesView.DisplayName(entry.PlayerName)} (#{entry.PlayerId})\n" +
                $"-# By {MemberRolesView.DisplayName(entry.ModeratorName)} (#{entry.ModeratorId}) · " +
                $"<t:{entry.CreatedAt.ToUnixTimeSeconds()}:f>");

            if (!string.IsNullOrWhiteSpace(entry.Reason))
            {
                var reason = entry.Reason.Replace("``", "`\u200B`");
                panel.WithTextDisplay($"```\n{reason}\n```");
            }
        }

        if (history.TotalPages > 1)
            panel.WithActionRow(row => row
                .WithButton("Previous", $"guild_history:{page - 1},{filter}", ButtonStyle.Secondary,
                    disabled: !history.HasPreviousPage)
                .WithButton("Next", $"guild_history:{page + 1},{filter}", ButtonStyle.Secondary,
                    disabled: !history.HasNextPage));

        return new ComponentBuilderV2().WithContainer(panel).WithActionRow(row =>
        {
            row.WithButton("Members", "guild_roles:1,all", ButtonStyle.Secondary);
            if (filter != "all") row.WithButton("Clear search", "guild_history:1,all", ButtonStyle.Secondary);
            row.WithButton("Refresh", $"guild_history:{page},{filter}", ButtonStyle.Secondary)
                .WithButton("Search", "guild_history_search", emote: new Emoji("🔎"));
        });
    }
}