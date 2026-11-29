using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.DiscordBot.Core.Extensions;
using GuildSaber.DiscordBot.Core.Handlers;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;

namespace GuildSaber.DiscordBot.Commands.Users;

public partial class UserModuleSlash
{
    [ComponentInteraction("ranking_achievement_bindings:*,*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public async Task ShowRankingAchievementBindingsAsync(ContextId contextId, string sessionId, int bindingPage)
    {
        var (editor, categories) = await (
            GetRankingAchievementEditorAsync(contextId, sessionId, defer: true).AsTask(),
            Cache.GetContextCategoriesAsync(contextId, Client.Value).AsTask()
        ).WhenAll();
        if (editor is null) return;

        var component = RankingAchievementBindingsView.BuildComponent(sessionId, editor, categories,
            editor.Definition.DiscordBindings?.RoleId is { } roleId ? Context.Guild.GetRole(roleId) : null,
            bindingPage).Build();

        await ModifyOriginalResponseAsync(x =>
        {
            x.Flags = MessageFlags.ComponentsV2;
            x.Components = component;
            x.AllowedMentions = AllowedMentions.None;
        });
    }

    [ComponentInteraction("ranking_achievement_role:*,*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task SetRankingAchievementRoleAsync(
        ContextId contextId, string sessionId, int bindingPage, string[] values)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId, request => values switch
        {
            [] => request with { DiscordBindings = null },
            [var value, ..] when DiscordRoleId.TryParse(value).TryGetValue(out var roleId)
                                 && Context.Guild.GetRole(roleId) is not null
                => request with { DiscordBindings = new DiscordBindings(roleId) },
            _ => Failure<SaveAchievement>("This role is no longer available in this Discord server.")
        }, bindingPage);

    [ComponentInteraction("ranking_achievement_role_clear:*,*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task ClearRankingAchievementRoleAsync(ContextId contextId, string sessionId, int bindingPage)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId,
            request => request with { DiscordBindings = null }, bindingPage);

    [ComponentInteraction("ranking_achievement_role_color:*,*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task UseRankingAchievementRoleColorAsync(ContextId contextId, string sessionId, int bindingPage)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId,
            request => request.DiscordBindings?.RoleId is { } roleId && Context.Guild.GetRole(roleId) is { } role
                ? Success(request with
                {
                    Info = request.Info with
                    {
                        Color = unchecked((int)(0xFF000000 | role.Colors.PrimaryColor.RawValue))
                    }
                })
                : Failure<SaveAchievement>("Choose an existing Discord role first."), bindingPage);
}

file static class RankingAchievementBindingsView
{
    public static ComponentBuilderV2 BuildComponent(
        string sessionId, RankingAchievementEditor editor, CategoryResponses.Category[] categories,
        IRole? role, int page)
    {
        var definition = editor.Definition;
        var args = $"{editor.ContextId},{sessionId}";
        var name = editor.Original?.Info.Name ?? definition.Info.Name;
        var builder = new ComponentBuilderV2().WithContainer(container => container
            .WithAccentColor(new Color((uint)definition.Info.Color & 0xFFFFFF))
            .WithTextDisplay($"### {Format.Sanitize(name.Length == 0 ? "New achievement" : name)}")
            .WithTextDisplay("Discord role " + (definition.DiscordBindings?.RoleId is { } roleId
                ? role is null ? $"Deleted role #{roleId}" : $"<@&{roleId}>"
                : "None"))
            .WithActionRow(row => row.WithSelectMenu(new SelectMenuBuilder()
                .WithCustomId($"ranking_achievement_role:{args},{page}")
                .WithType(ComponentType.RoleSelect).WithMinValues(0).WithMaxValues(1)
                .WithPlaceholder("Choose a Discord role")
                .WithDefaultValues(role is null ? [] : [SelectMenuDefaultValue.FromRole(role)]))));

        if (editor is { Original: { } saved, HasChanges: true })
            builder.WithTextDisplay("**Unsaved changes** · Saved → Proposed\n" +
                                    definition.DescribeValues(saved.ToSaveRequest(), categories, onlyChanges: true));

        return builder.WithActionRow(row => row
            .WithButton("Back", $"ranking_achievement_editor:{args}", ButtonStyle.Secondary)
            .WithButton("Clear role", $"ranking_achievement_role_clear:{args},{page}", ButtonStyle.Secondary,
                disabled: definition.DiscordBindings?.RoleId is null)
            .WithButton("Use role color", $"ranking_achievement_role_color:{args},{page}", ButtonStyle.Secondary,
                disabled: role is null));
    }
}