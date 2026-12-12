using CSharpFunctionalExtensions;
using Discord;
using Discord.Interactions;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Helpers;
using GuildSaber.DiscordBot.Core.Extensions;
using Microsoft.Extensions.Caching.Hybrid;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberResponses;

namespace GuildSaber.DiscordBot.Commands.GuildLeader;

public partial class GuildLeaderModuleSlash
{
    private static readonly HybridCacheEntryOptions _roleMenuOptions = new()
    {
        Expiration = TimeSpan.FromMinutes(20), LocalCacheExpiration = TimeSpan.FromMinutes(20)
    };

    [ComponentInteraction("guild_roles_search")]
    public Task OpenMemberSearchAsync() => RespondWithModalAsync<MemberSearchModal>("guild_roles_find");

    [ComponentInteraction("guild_bans_search")]
    public Task OpenBanSearchAsync()
        => RespondWithModalAsync<MemberSearchModal>("guild_bans_find",
            modifyModal: modal => modal.WithTitle("Find a banned player"));

    [ModalInteraction("guild_roles_find")]
    public Task FindMemberAsync(MemberSearchModal modal) => SearchRosterAsync(modal, "all");

    [ModalInteraction("guild_bans_find")]
    public Task FindBannedPlayerAsync(MemberSearchModal modal) => SearchRosterAsync(modal, "bans");

    private async Task SearchRosterAsync(MemberSearchModal modal, string list)
    {
        await DeferAsync(ephemeral: true);
        var search = modal.Search.Trim();
        if (search.Length == 0)
        {
            await ShowMemberRolesAsync(1, list);
            return;
        }

        // Keep arbitrary player names out of Discord's length-limited component IDs.
        var filter = $"{list}_{Context.Interaction.Id}";
        await Cache.SetAsync(SearchKey(filter), search, _roleMenuOptions);
        await ShowMemberRolesAsync(1, filter);
    }

    private string SearchKey(string filter) => $"GuildRoleSearch_{Context.Guild.Id}_{Context.User.Id}_{filter}";

    [ComponentInteraction("guild_roles:*,*")]
    public Task ShowMemberRolesAsync(int page, string filter) => LoadMemberRolesAsync(page, filter);

    private async Task LoadMemberRolesAsync(int page, string filter, string? notice = null)
    {
        var guildId = await (Context.Interaction.HasResponded ? Task.CompletedTask : DeferAsync(ephemeral: true),
            GetGuildIdAsync().AsTask()).WhenAll();
        var bans = MemberRolesView.IsBanList(filter);
        var canModerate = await CanModerateAsync();
        if (bans && !canModerate)
        {
            await ReportRoleErrorAsync("Only guild leaders can view the ban list.");
            return;
        }

        string? search = null;
        if (filter is not ("all" or "staff" or "bans"))
        {
            search = await Cache.GetOrCreateAsync<string?>(SearchKey(filter),
                static _ => ValueTask.FromResult<string?>(null));
            if (search is null)
            {
                filter = bans ? "bans" : "all";
                page = 1;
            }
        }

        var options = new PaginatedRequestOptions<EMemberSorters>(
            Page: Math.Max(1, page), PageSize: 20,
            SortBy: bans ? EMemberSorters.EditedAt : EMemberSorters.PlayerName,
            Order: bans ? EOrder.Desc : EOrder.Asc);

        Task<Result<PagedList<Member>>> LoadAsync(int number)
            => bans
                ? Client.Value.Guilds.GetBansAsync(guildId, new BanFilters(search), options with { Page = number })
                : Client.Value.Guilds.GetMembersAsync(guildId, new Filters(search, StaffOnly: filter == "staff"),
                    options with { Page = number });

        var result = await LoadAsync(options.Page);
        if (result.TryGetValue(out var current, out _) && current.Page > Math.Max(1, current.TotalPages))
            result = await LoadAsync(Math.Max(1, current.TotalPages));

        if (!result.TryGetValue(out var members, out var error))
        {
            await ReportRoleErrorAsync(notice is null ? error : $"{notice} Could not reload the list. {error}");
            return;
        }

        await UpdateRoleMenuAsync(MemberRolesView.Roster(members, filter, search, canModerate, notice));
    }

    [ComponentInteraction("guild_roles_member:*,*")]
    public Task PickGuildMemberAsync(int page, string filter, string[] values)
        => values is [var value] && PlayerId.TryParse(value, out var playerId)
            ? OpenRoleEditorAsync(playerId, page, filter)
            : RespondAsync("Choose a guild member.", ephemeral: true);

    [ComponentInteraction("guild_roles_discord:*,*")]
    public async Task PickDiscordMemberAsync(int page, string filter, string[] values)
    {
        await DeferAsync(ephemeral: true);
        if (values is not [var value] || !DiscordId.TryParse(value).TryGetValue(out var id))
        {
            await ReportRoleErrorAsync("Choose a Discord user.");
            return;
        }

        if (!(await Client.Value.Players.LookupPlayerIdByDiscordIdAsync(id)).TryGetValue(out var player, out var error))
        {
            await ReportRoleErrorAsync(error);
            return;
        }

        if (player is not { } playerId)
        {
            await ReportRoleErrorAsync("That Discord account isn't linked. Search by GuildSaber name or player ID.");
            return;
        }

        await OpenRoleEditorAsync(playerId, page, filter);
    }

    private async Task OpenRoleEditorAsync(PlayerId playerId, int page, string filter)
    {
        var (guildId, result) = await (
            Context.Interaction.HasResponded ? Task.CompletedTask : DeferAsync(ephemeral: true),
            GetGuildIdAsync().AsTask(), Client.Value.Players.GetExtendedByIdAsync(playerId)).WhenAll();
        if (!result.TryGetValue(out var profile, out var error))
        {
            await ReportRoleErrorAsync(error);
            return;
        }

        if (profile?.ActiveMember(guildId) is not { } member)
        {
            await ReportRoleErrorAsync("That player isn't an active member of this guild.");
            await ShowMemberRolesAsync(page, filter);
            return;
        }

        var session = Context.Interaction.Id.ToString();
        var editor = new MemberRoleEditor(Context.User.DiscordId, guildId, playerId, profile.Player.PlayerInfo.Username,
            profile.Player.PlayerLinkedAccounts.DiscordId, member.Permissions, page, filter, member.EditedAt,
            !member.Permissions.HasFlag(EPermission.GuildLeader) && await CanModerateAsync());
        await Cache.SetAsync($"GuildRoleEditor_{session}", editor, _roleMenuOptions);
        await ShowTeamRolesAsync(session, editor, editor.Teams);
    }

    [ComponentInteraction("guild_roles_edit:*,*")]
    public async Task EditTeamRolesAsync(string session, int roles)
    {
        if (await GetRoleEditorAsync(session) is { } editor)
            await ShowTeamRolesAsync(session, editor, (EPermission)roles);
    }

    [ComponentInteraction("guild_roles_save:*,*")]
    public async Task SaveTeamRolesAsync(string session, int roles)
    {
        if (await GetRoleEditorAsync(session) is not { } editor) return;

        var request = new SetMemberRoles(editor.Teams, (EPermission)roles, editor.EditedAt);
        var result = await Client.Value.Guilds.SetMemberRolesAsync(editor.GuildId, editor.PlayerId, request);
        if (result.IsFailure)
        {
            await ReportRoleErrorAsync(result.Error);
            await OpenRoleEditorAsync(editor.PlayerId, editor.Page, editor.Filter);
            return;
        }

        await FinishEditAsync(session, editor,
            $"Saved roles for {MemberRolesView.DisplayName(editor.Name)} (#{editor.PlayerId}).");
    }

    private async Task FinishEditAsync(string session, MemberRoleEditor editor, string notice)
    {
        if (editor.DiscordId is { } id)
            await Cache.InvalidateUserPermissionsAsync(id);
        await Cache.RemoveAsync($"GuildRoleEditor_{session}");
        await LoadMemberRolesAsync(editor.Page, editor.Filter, notice);
    }

    private async ValueTask<MemberRoleEditor?> GetRoleEditorAsync(string session, bool defer = true)
    {
        var (guildId, editor) = await (defer ? DeferAsync(ephemeral: true) : Task.CompletedTask,
            GetGuildIdAsync().AsTask(),
            Cache.GetOrCreateAsync<MemberRoleEditor?>($"GuildRoleEditor_{session}",
                static _ => ValueTask.FromResult<MemberRoleEditor?>(null)).AsTask()).WhenAll();
        if (editor is not null && editor.OwnerId == Context.User.DiscordId && editor.GuildId == guildId)
            return editor;

        if (!defer) await DeferAsync(ephemeral: true);
        await ReportRoleErrorAsync("This editor expired. Choose the member again.");
        await ShowMemberRolesAsync(1, "all");
        return null;
    }

    private Task ShowTeamRolesAsync(string session, MemberRoleEditor editor, EPermission roles)
    {
        var rankingIcon = Context.Guild.Emotes.FirstOrDefault(x => x.Name == "RankingTeamStonks")?.ToString() ?? "📈";
        return UpdateRoleMenuAsync(MemberRolesView.Editor(session, editor, roles, rankingIcon));
    }

    private Task ReportRoleErrorAsync(string message)
        => FollowupAsync(Format.Sanitize(message).Truncate(1800), ephemeral: true,
            allowedMentions: AllowedMentions.None);

    private Task UpdateRoleMenuAsync(ComponentBuilderV2 builder)
        => ModifyOriginalResponseAsync(x =>
        {
            x.Flags = MessageFlags.ComponentsV2;
            x.Components = builder.Build();
            x.AllowedMentions = AllowedMentions.None;
        });
}

public class MemberSearchModal : IModal
{
    public string Title => "Find a guild member";

    [InputLabel("Player name or #ID", "Enter part of a name or an exact GuildSaber player ID, for example #42.")]
    [ModalTextInput("search", minLength: 1, maxLength: 100)]
    public string Search { get; set; } = "";
}

internal sealed record MemberRoleEditor(
    DiscordId OwnerId,
    GuildId GuildId,
    PlayerId PlayerId,
    string Name,
    DiscordId? DiscordId,
    EPermission Permissions,
    int Page,
    string Filter,
    DateTimeOffset EditedAt,
    bool CanModerate)
{
    public EPermission Teams => Permissions & TeamRoles;
}