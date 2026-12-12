using System.Text;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Helpers;
using GuildSaber.Common.Settings;
using GuildSaber.CSharpClient;
using GuildSaber.DiscordBot.Core.Extensions;

namespace GuildSaber.DiscordBot.Commands.Users;

public partial class UserModuleSlash
{
    [SlashCommand("search_guild", "Search for guilds by a query")]
    public async Task Guilds(
        [Summary("search", "The search term to find guilds")] string? search = null,
        [Summary("page", "Page number for pagination"), MinValue(1)] int page = 1,
        [Summary("Visibility")] EDisplayChoice displayChoice = EDisplayChoice.Visible
    ) => await RespondAsync(ephemeral: displayChoice.ToEphemeral(), allowedMentions: AllowedMentions.None,
        components: (await SearchGuildsCommand.GetGuildsComponentAsync(search, page, Client.Value, LinkSettings.Value))
        .Build());

    [ComponentInteraction("guilds_page:*")]
    public Task GuildsPageAsync(int page) => GuildsSearchPageAsync(page, "");

    [ComponentInteraction("guilds_prev_*_*")]
    public Task GuildsPreviousPage(string search, int page) => GuildsSearchPageAsync(page, search);

    [ComponentInteraction("guilds_next_*_*")]
    public Task GuildsNextPage(string search, int page) => GuildsSearchPageAsync(page, search);

    [ComponentInteraction("guilds_search:*,*")]
    public async Task GuildsSearchPageAsync(int page, string search)
    {
        var component = (await SearchGuildsCommand
                .GetGuildsComponentAsync(search, page, Client.Value, LinkSettings.Value))
            .Build();
        await ((SocketMessageComponent)Context.Interaction).UpdateAsync(msg =>
        {
            msg.Components = component;
            msg.AllowedMentions = AllowedMentions.None;
        });
    }
}

/// <summary>
/// Static class used to hold functions for the current command.
/// </summary>
file static class SearchGuildsCommand
{
    public static async Task<ComponentBuilderV2> GetGuildsComponentAsync(
        string? search, int page, GuildSaberClient client, LinkSettings linkSettings)
    {
        if (string.IsNullOrWhiteSpace(search)) search = null;
        var pageOption = new PaginatedRequestOptions<GuildRequests.EGuildSorter>
        {
            Page = Math.Max(1, page),
            PageSize = 5,
            MaxPage = 20,
            Order = EOrder.Desc,
            SortBy = search is null
                ? GuildRequests.EGuildSorter.Popularity
                : GuildRequests.EGuildSorter.Name
        };

        var guilds = await client.Guilds.GetAsync(search, pageOption);

        return !guilds.TryGetValue(out var pagedGuilds, out var error)
            ? new ComponentBuilderV2().WithTextDisplay($"Error fetching guilds: {error}")
            : BuildGuildsComponent(pagedGuilds, search, linkSettings);
    }

    private static ComponentBuilderV2 BuildGuildsComponent(
        in PagedList<GuildResponses.Guild> pagedGuilds,
        string? search,
        LinkSettings linkSettings)
    {
        var builder = new ComponentBuilderV2();

        var query = search is null ? "" : $" matching {Format.Code(search.Replace('`', '\'').Truncate(100))}";
        if (pagedGuilds.Data.Length == 0)
            return builder.WithTextDisplay(pagedGuilds.Page != 1
                ? $"No guilds found{query} on page {pagedGuilds.Page}. Try page 1."
                : $"No guilds found{query}.");

        foreach (var guild in pagedGuilds.Data)
            builder.WithContainer(BuildGuildDisplayContainer(guild, linkSettings));

        var summary = $"Found **{pagedGuilds.TotalCount}** guilds{query}.";
        if (pagedGuilds.TotalPages <= 1) return builder.WithTextDisplay(summary);

        string PageId(int page) => search is null ? $"guilds_page:{page}" : $"guilds_search:{page},{search}";

        var current = pagedGuilds.Page;
        var total = pagedGuilds.TotalPages;
        builder.WithTextDisplay($"(Page **{current}**/{total}) {summary}");
        var previous = PageId(current - 1);
        var next = PageId(current + 1);
        if (previous.Length > 100 || next.Length > 100)
            return builder.WithTextDisplay("Run /search_guild with the page number or a shorter search term.");

        return builder.WithActionRow(row => row
            .WithButton("Previous Page", previous, disabled: current <= 1)
            .WithButton("Next Page", next, disabled: current >= total));
    }

    private static ContainerBuilder BuildGuildDisplayContainer(GuildResponses.Guild guild, LinkSettings linkSettings)
    {
        var sb = new StringBuilder()
            .Append("## ").Append(guild.Info.Name)
            .Append(" **[").Append(guild.Info.SmallName).AppendLine("]**")
            .AppendLine()
            .AppendLine(guild.Info.Description)
            .AppendLine();

        var rules = guild.Requirements;
        sb.Append("**").Append(guild.Status).Append("** · ").AppendLine(rules.AdmissionMode);
        string?[] limits = [rules.RankLimit, rules.PerformanceLimit, rules.PlayLimit, rules.AgeLimit];
        if (limits.Any(x => x is not null))
            sb.AppendLine(string.Join(" · ", limits.Where(x => x is not null)));

        if (guild.DiscordInfo.InviteCode is { } inviteCode)
            sb.AppendLine()
                .Append("[Join Discord Server](https://discord.gg/")
                .Append(inviteCode).Append(')');

        var container = new ContainerBuilder()
            .WithAccentColor(Color.FromArgb(guild.Info.Color))
            .WithSection(sectionBuilder => sectionBuilder
                .WithAccessory(
                    new ThumbnailBuilder().WithMedia($"{linkSettings.CdnBaseUri}guilds/{guild.Id}/logo.jpg"))
                .WithTextDisplay(sb.ToString()));

        return container;
    }
}