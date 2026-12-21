using Discord;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Helpers;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberResponses;

namespace GuildSaber.DiscordBot.Commands.GuildLeader;

internal static class MemberRolesView
{
    private static readonly (EPermission Permission, string Name, string Icon, string Description)[] _teams =
    [
        (EPermission.MemberTeam, "Member Team", "👥", "Review applications in `/members`."),
        (EPermission.RankingTeam, "Ranking Team", "📈",
            "Manage ranked maps, categories and achievements in `/ranking`."),
        (EPermission.ScoringTeam, "Scoring Team", "💸", "Confirm or refuse scores in `/scoring`.")
    ];

    public static bool IsBanList(string filter)
        => filter == "bans" || filter.StartsWith("bans_", StringComparison.Ordinal);

    public static string DisplayName(string value)
        => Format.Code(value.ReplaceLineEndings(" ").Replace('`', '\'').Truncate(100));

    public static ComponentBuilderV2 Roster(
        PagedList<Member> members, string filter, string? search, bool canModerate, string? notice = null)
    {
        var bans = IsBanList(filter);
        var title = bans ? "Guild bans" : filter == "staff" ? "Guild staff" : "Guild members";
        var matches = search is null ? "" : $" matching {DisplayName(search)}";
        var page = members.Page;
        var pagination = members.TotalPages > 1 ? $" · Page {page}/{members.TotalPages}" : "";
        var panel = new ContainerBuilder().WithTextDisplay(
            $"### {(bans ? "🚫" : "👥")} {title} · {members.TotalCount}{matches}{pagination}");
        if (notice is not null)
            panel.WithTextDisplay($"✅ {notice}");

        if (members.Data.Length == 0)
            panel.WithTextDisplay(bans ? "No bans found." : "No members found.");
        else
            panel.WithActionRow(row => row.WithSelectMenu(new SelectMenuBuilder()
                .WithCustomId(bans ? $"guild_bans_player:{page},{filter}" : $"guild_roles_member:{page},{filter}")
                .WithPlaceholder(bans ? "Choose a player to review a ban" : "Choose a guild member")
                .WithOptions(members.Data.Select(MemberOption).ToList())));

        if (members.TotalPages > 1)
            panel.WithActionRow(row => row
                .WithButton("Previous", $"guild_roles:{page - 1},{filter}", ButtonStyle.Secondary,
                    disabled: !members.HasPreviousPage)
                .WithButton("Next", $"guild_roles:{page + 1},{filter}", ButtonStyle.Secondary,
                    disabled: !members.HasNextPage));

        if (!bans)
            panel.WithActionRow(row => row.WithSelectMenu(new SelectMenuBuilder()
                .WithCustomId($"guild_roles_discord:{page},{filter}")
                .WithType(ComponentType.UserSelect)
                .WithPlaceholder("Or find a linked Discord user")
                .WithMinValues(1).WithMaxValues(1)));

        return new ComponentBuilderV2().WithContainer(panel).WithActionRow(row =>
        {
            if (bans)
            {
                row.WithButton("Members", "guild_roles:1,all", ButtonStyle.Secondary);
                if (search is not null) row.WithButton("All bans", "guild_roles:1,bans", ButtonStyle.Secondary);
                row.WithButton("Search bans", "guild_bans_search", emote: new Emoji("🔎"));
                return;
            }

            row.WithButton("Back", "guild_settings", ButtonStyle.Secondary)
                .WithButton(filter == "all" ? "Staff only" : "All members",
                    filter == "all" ? "guild_roles:1,staff" : "guild_roles:1,all", ButtonStyle.Secondary);
            if (canModerate)
                row.WithButton("Bans", "guild_roles:1,bans", ButtonStyle.Secondary)
                    .WithButton("History", "guild_history:1,all", ButtonStyle.Secondary);
            row.WithButton("Search", "guild_roles_search", emote: new Emoji("🔎"));
        });
    }

    public static ComponentBuilderV2 ConfirmUnban(Member member, int page, string filter)
        => new ComponentBuilderV2().WithContainer(panel => panel
            .WithTextDisplay($"### Lift the ban on {DisplayName(member.PlayerName ?? "Player")} · #{member.PlayerId}?\n"
                             +
                             $"Banned <t:{member.EditedAt.ToUnixTimeSeconds()}:f>. They can join or apply again. " +
                             "Previous membership and roles won't be restored.")
            .WithActionRow(row => row.WithButton("Cancel", $"guild_roles:{page},{filter}", ButtonStyle.Secondary)
                .WithButton("Unban", $"guild_unban:{member.PlayerId},{member.EditedAt.UtcTicks},{page},{filter}",
                    ButtonStyle.Success)));

    private static SelectMenuOptionBuilder MemberOption(Member member)
    {
        var label = $"{member.PlayerName?.ReplaceLineEndings(" ").Truncate(80)} · #{member.PlayerId}";
        if (member.JoinState == EJoinState.Banned)
            return new SelectMenuOptionBuilder(label, member.PlayerId.ToString(),
                $"Banned {member.EditedAt:yyyy-MM-dd} UTC");

        var teams = _teams.Where(team => member.Permissions.HasFlag(team.Permission)).ToArray();
        var names = teams.Select(team => team.Name);
        var icon = teams.FirstOrDefault().Icon;
        if (member.Permissions.HasFlag(EPermission.GuildLeader))
        {
            icon = "👑";
            names = names.Prepend("Guild leader");
        }

        return new SelectMenuOptionBuilder(label, member.PlayerId.ToString(),
            icon is null ? "No team roles" : string.Join(" · ", names),
            icon is null ? null : new Emoji(icon));
    }

    public static ComponentBuilderV2 Editor(string session, MemberRoleEditor editor, EPermission roles,
                                            string rankingIcon)
    {
        var leader = editor.Permissions.HasFlag(EPermission.GuildLeader) ? " · 👑 Guild leader" : "";
        var hint = editor.DiscordId is null
            ? "They'll need to link Discord on Cube Community and refresh their links on GuildSaber."
            : "Changes apply on save.";
        var panel = new ContainerBuilder()
            .WithTextDisplay(
                $"### {DisplayName(editor.Name)} · #{editor.PlayerId}{leader}\n-# GuildSaber team roles · {hint}")
            .WithSeparator();
        foreach (var (permission, label, icon, description) in _teams)
        {
            var (status, action, style) = (editor.Teams.HasFlag(permission), roles.HasFlag(permission)) switch
            {
                (false, false) => ("", "Add", ButtonStyle.Primary),
                (true, true) => (" · Assigned", "Remove", ButtonStyle.Secondary),
                (false, true) => (" · Adding", "Undo", ButtonStyle.Secondary),
                (true, false) => (" · Removing", "Undo", ButtonStyle.Secondary)
            };
            var emoji = permission == EPermission.RankingTeam ? rankingIcon : icon;
            panel.WithSection(section => section
                .WithTextDisplay($"{emoji} **{label}**{status}\n-# {description}")
                .WithAccessory(new ButtonBuilder(action, $"guild_roles_edit:{session},{(int)(roles ^ permission)}",
                    style)));
        }

        var dirty = editor.Teams != roles;
        if (editor.CanModerate && !editor.Permissions.HasFlag(EPermission.GuildLeader))
            panel.WithSeparator().WithActionRow(row => row
                .WithButton("Kick…", $"guild_member_kick:{session}", ButtonStyle.Secondary, disabled: dirty)
                .WithButton("Ban…", $"guild_member_ban:{session}", ButtonStyle.Danger, disabled: dirty));

        return new ComponentBuilderV2().WithContainer(panel)
            .WithActionRow(row => row
                .WithButton(dirty ? "Discard" : "Back", $"guild_roles:{editor.Page},{editor.Filter}",
                    ButtonStyle.Secondary)
                .WithButton("Save roles", $"guild_roles_save:{session},{(int)roles}", ButtonStyle.Success,
                    disabled: !dirty));
    }
}