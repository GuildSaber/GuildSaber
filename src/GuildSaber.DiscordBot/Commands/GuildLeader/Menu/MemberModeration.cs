using Discord;
using Discord.Interactions;
using GuildSaber.Api.Shared;
using GuildSaber.DiscordBot.Core.Extensions;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberResponses;

namespace GuildSaber.DiscordBot.Commands.GuildLeader;

public partial class GuildLeaderModuleSlash
{
    private async ValueTask<bool> CanModerateAsync()
        => (await Cache.GetUserPermissionsOnDiscordGuildsAsync(Context.User.DiscordId, Services))
            .DiscordGuildPermissions.GetValueOrDefault(Context.Guild.DiscordId).HasFlag(EPermission.GuildLeader);

    [ComponentInteraction("guild_member_kick:*")]
    public Task OpenKickAsync(string session) => OpenRemovalAsync(session, ban: false);

    [ComponentInteraction("guild_member_ban:*")]
    public Task OpenBanAsync(string session) => OpenRemovalAsync(session, ban: true);

    private async Task OpenRemovalAsync(string session, bool ban)
    {
        if (await GetRoleEditorAsync(session, defer: false) is not { } editor) return;
        if (!editor.CanModerate || !await CanModerateAsync())
        {
            await RespondAsync("You can't remove this member.", ephemeral: true);
            return;
        }

        var action = ban ? "Ban" : "Kick";
        var consequence = ban
            ? "They can't join or apply again until a guild leader lifts the ban."
            : "They can join or apply again under the current guild rules.";
        await RespondWithModalAsync<RemoveMemberModal>($"guild_member_{(ban ? "ban" : "kick")}_submit:{session}",
            modifyModal: modal => modal.WithTitle($"{action} member #{editor.PlayerId}?")
                .AddTextDisplay($"This removes {MemberRolesView.DisplayName(editor.Name)} from this guild, clears " +
                                "their team roles and rankings, and resets their achievement card choices in every " +
                                $"guild context. {consequence}"));
    }

    [ModalInteraction("guild_member_kick_submit:*")]
    public Task KickAsync(string session, RemoveMemberModal modal) => RemoveMemberAsync(session, modal, ban: false);

    [ModalInteraction("guild_member_ban_submit:*")]
    public Task BanAsync(string session, RemoveMemberModal modal) => RemoveMemberAsync(session, modal, ban: true);

    private async Task RemoveMemberAsync(string session, RemoveMemberModal modal, bool ban)
    {
        if (await GetRoleEditorAsync(session) is not { } editor) return;
        if (!editor.CanModerate || !await CanModerateAsync())
        {
            await ReportRoleErrorAsync("You can't remove this member.");
            return;
        }

        ModerateMember request = ban
            ? new ModerateMember.Ban(editor.EditedAt, modal.Reason)
            : new ModerateMember.Kick(editor.EditedAt, modal.Reason);
        var result = await Client.Value.Guilds.ModerateMemberAsync(editor.GuildId, editor.PlayerId, request);
        if (result.IsFailure)
        {
            await ReportRoleErrorAsync(result.Error);
            await ShowMemberRolesAsync(editor.Page, editor.Filter);
            return;
        }

        await FinishEditAsync(session, editor,
            $"{(ban ? "Banned" : "Kicked")} {MemberRolesView.DisplayName(editor.Name)} (#{editor.PlayerId}).");
    }

    private async Task<bool> BeginBanReviewAsync()
    {
        await DeferAsync(ephemeral: true);
        if (await CanModerateAsync()) return true;
        await ReportRoleErrorAsync("Only guild leaders can review bans.");
        return false;
    }

    [ComponentInteraction("guild_bans_player:*,*")]
    public async Task PickBannedPlayerAsync(int page, string filter, string[] values)
    {
        if (!await BeginBanReviewAsync()) return;
        if (values is not [var value] || !PlayerId.TryParse(value, out var playerId))
        {
            await ReportRoleErrorAsync("Choose a banned player.");
            return;
        }

        var result = await Client.Value.Guilds.GetBansAsync(await GetGuildIdAsync(), new BanFilters($"#{playerId}"),
            new PaginatedRequestOptions<EMemberSorters>(PageSize: 1));
        if (!result.TryGetValue(out var bans, out var error))
        {
            await ReportRoleErrorAsync(error);
            return;
        }

        if (bans.Data is not [var member] || member.PlayerId != playerId)
        {
            await ReportRoleErrorAsync("This player is no longer banned.");
            await ShowMemberRolesAsync(page, filter);
            return;
        }

        await UpdateRoleMenuAsync(MemberRolesView.ConfirmUnban(member, page, filter));
    }

    [ComponentInteraction("guild_unban:*,*,*,*")]
    public async Task UnbanAsync(PlayerId playerId, long editedTicks, int page, string filter)
    {
        if (!await BeginBanReviewAsync()) return;
        var request = new ModerateMember.Unban(new DateTimeOffset(editedTicks, TimeSpan.Zero));
        var result = await Client.Value.Guilds.ModerateMemberAsync(await GetGuildIdAsync(), playerId, request);
        if (result.IsFailure) await ReportRoleErrorAsync(result.Error);
        await LoadMemberRolesAsync(page, filter, result.IsSuccess ? $"Lifted the ban on #{playerId}." : null);
    }
}

public class RemoveMemberModal : IModal
{
    public string Title => "Remove member";

    [InputLabel("Reason (optional)", "The player will see this in their GuildSaber inbox.")]
    [ModalTextInput("reason", TextInputStyle.Paragraph, maxLength: 1000)]
    [RequiredInput(false)]
    public string? Reason { get; set; }
}