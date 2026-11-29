using Discord;
using Discord.Interactions;
using GuildSaber.Common.Helpers;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.DiscordBot.Commands.Users.Me;
using GuildSaber.DiscordBot.Core.AutocompleteHandlers;
using GuildSaber.DiscordBot.Core.Extensions;
using GuildSaber.DiscordBot.Core.Handlers;
using QuestPDF.Fluent;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

// ReSharper disable CheckNamespace
namespace GuildSaber.DiscordBot.Commands.Users;

public partial class UserModuleSlash
{
    [SlashCommand("me", "Get information about your account")]
    public async Task Me(
        [Autocomplete<ContextAutocompleteHandler>] ContextId contextId,
        [Summary("User", "The user to get the player card for (you if empty)")] IUser? user = null,
        [Summary("Visibility")] EDisplayChoice displayChoice = EDisplayChoice.Visible)
    {
        var (guildExtended, player) = await (
                DeferAsync(ephemeral: displayChoice.ToEphemeral()),
                GetGuildExtendedAsync().AsTask(),
                GetPlayerAsync(user).AsTask())
            .WhenAll();

        var client = Client.Value;
        if (!guildExtended.Contexts.Any(x => x.Id == contextId))
        {
            await FollowupAsync("That context is unavailable in this server.", ephemeral: displayChoice.ToEphemeral());
            return;
        }

        using var publicClient =
            displayChoice.ToEphemeral() ? null : GuildSaberClient.GetNonAuthenticatedClient(Services);
        var (progress, contextStats, avatarBytes, guildLogoBytes) = await (
                (publicClient ?? client).AchievementStats.GetByPlayerIdAsync(player.Id, contextId),
                client.ContextStats.GetByPlayerIdAsync(player.Id, contextId),
                client.HttpClient.GetByteArrayAsync(player.PlayerInfo.AvatarUrl),
                client.HttpClient.GetByteArrayAsync(client.Guilds.GetLogoUrl(guildExtended.Guild.Id)))
            .WhenAll();

        var achievementProgress = progress.Unwrap() ?? (user is null
            ? throw new InteractionHandler.CurrentPlayerDidNotJoinGuildContextException()
            : throw new InteractionHandler.PlayerIsNotInGuildContextException());
        var xpBalanceName = achievementProgress.MainLine?.Next is CheckpointProgress.Visible
        {
            Requirement: RequirementProgress.XpThreshold { RequiredXpCategoryId: { } categoryId }
        }
            ? guildExtended.Categories.Where(x => x.Id == categoryId).Select(x => x.Info.Name).FirstOrDefault()
              ?? $"Category #{categoryId}"
            : null;

        var playerCardImageByte = new PlayerCardView(
                player,
                achievementProgress,
                contextStats.Unwrap() ?? (user is null
                    ? throw new InteractionHandler.CurrentPlayerDidNotJoinGuildContextException()
                    : throw new InteractionHandler.PlayerIsNotInGuildContextException()),
                avatarBytes: avatarBytes,
                guildLogoBytes: guildLogoBytes,
                xpBalanceName: xpBalanceName,
                categoryNames: guildExtended.Categories
                    .Where(category => category.ContextId == contextId)
                    .Select(category => category.Info.Name).ToArray())
            .GenerateImages().First();

        using var stream = new MemoryStream();
        await stream.WriteAsync(playerCardImageByte);
        stream.Position = 0;

        await FollowupWithFileAsync(stream,
            fileName: "PlayerCard.png",
            text: $"[Profile Link](<https://beatleader.com/u/{player.PlayerLinkedAccounts.BeatLeaderId}>)",
            ephemeral: displayChoice.ToEphemeral()
        );
    }
}