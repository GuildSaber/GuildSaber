using System.Text;
using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.CSharpClient.Routes.Guilds;
using GuildSaber.DiscordBot.Core.Handlers;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses;

namespace GuildSaber.DiscordBot.Commands.Users;

public partial class UserModuleSlash
{
    [ComponentInteraction("ranking_achievement_delete:*,*,*,*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public async Task ConfirmRankingAchievementDeletionAsync(
        ContextId contextId, int achievementId, int categoryFilter, int page, int categoryPage)
    {
        if (!(await (
                DeferRankingInteractionAsync(),
                Client.Value.Achievements.GetForEditAsync(contextId, new AchievementId(achievementId))
            ).WhenAll()).TryGetValue(out var achievement, out var error))
        {
            await FollowupAsync(error, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        if (achievement is not { } existing || existing.ContextId != contextId)
        {
            await ShowRankingAchievementsAsync(contextId, categoryFilter, page, categoryPage);
            await FollowupAsync("This achievement no longer exists in this context.", ephemeral: true);
            return;
        }

        var component = RankingAchievementDeletionView.BuildComponent(existing,
            new RankingAchievementNavigation(categoryFilter, page, categoryPage)).Build();

        await ModifyOriginalResponseAsync(x =>
        {
            x.Flags = MessageFlags.ComponentsV2;
            x.Components = component;
            x.AllowedMentions = AllowedMentions.None;
        });
    }

    [ComponentInteraction("ranking_achievement_delete_confirm:*,*,*,*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public async Task DeleteRankingAchievementAsync(
        ContextId contextId, int achievementId, int categoryFilter, int page, int categoryPage)
    {
        if (!(await (
                DeferRankingInteractionAsync(),
                Client.Value.Achievements.DeleteWithConflictAsync(contextId, new AchievementId(achievementId))
            ).WhenAll()).TryGetValue(out var deleted, out var error))
        {
            await ShowAchievementDeletionErrorAsync(error);
            return;
        }

        await ShowRankingAchievementsAsync(contextId, categoryFilter, page, categoryPage);
        await FollowupAsync(deleted
                ? "Achievement deleted. Remaining level progression refreshes in the background."
                : "This achievement has already been deleted.",
            ephemeral: true);
    }

    private async Task ShowAchievementDeletionErrorAsync(AchievementDeletionError error)
    {
        if (error.Conflict is not { } conflict)
        {
            await FollowupAsync(error.Message, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        var references = string.Join("\n", conflict.References.Select(reference =>
                $"- **{Format.Sanitize(reference.Name)}** (#{reference.AchievementId}) lists " +
                string.Join(", ", reference.PrerequisiteIds.Select(id => $"#{id}")))
            .Concat(conflict.MapPoolReferences.Select(reference =>
                $"- **{Format.Sanitize(reference.Name)}** (#{reference.AchievementId}) uses " +
                $"category #{reference.CategoryId} in its map pool.")));
        var message = $"{conflict.Detail}\n\n{references}";
        if (message.Length <= 2_000)
        {
            await FollowupAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        await using var file = new MemoryStream(Encoding.UTF8.GetBytes(references));
        await FollowupWithFileAsync(file, "achievement-references.txt", conflict.Detail,
            ephemeral: true, allowedMentions: AllowedMentions.None);
    }
}

file static class RankingAchievementDeletionView
{
    public static ComponentBuilderV2 BuildComponent(AchievementEdit achievement,
                                                    RankingAchievementNavigation navigation)
    {
        var args = navigation.Arguments(achievement.ContextId, achievement.Id);
        return new ComponentBuilderV2().WithContainer(container => container.WithAccentColor(Color.Red)
            .WithTextDisplay($"### Delete achievement?\n**{Format.Sanitize(achievement.Info.Name)}** · " +
                             $"Achievement **#{achievement.Id}**\n\n" +
                             "This permanently removes its stored member progress and any explicit ranked-map " +
                             "associations. Remaining level progression refreshes in the background.")
            .WithActionRow(row => row
                .WithButton("Cancel", $"ranking_achievement:{args}", ButtonStyle.Secondary)
                .WithButton("Delete achievement", $"ranking_achievement_delete_confirm:{args}", ButtonStyle.Danger)));
    }
}