using System.Diagnostics;
using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.CSharpClient.Routes.Guilds.Achievements.Playlists;
using GuildSaber.DiscordBot.Core.AutocompleteHandlers;
using GuildSaber.DiscordBot.Core.Extensions;
using static GuildSaber.Api.Features.Guilds.Achievements.Lines.Http.AchievementLineResponses;

namespace GuildSaber.DiscordBot.Commands.Users;

public partial class UserModuleSlash
{
    public enum EPlaylistType
    {
        [ChoiceDisplay("All")]
        All = PlaylistRequests.PlaylistFilter.None,

        [ChoiceDisplay("Hide passed")]
        HidePassed = PlaylistRequests.PlaylistFilter.NoneWithPassedScores,

        [ChoiceDisplay("Hide passed & pending")]
        HidePassedAndPending = PlaylistRequests.PlaylistFilter.NoneWithPassedNorPendingScores
    }

    [SlashCommand("playlist", "Get playlists for map-based achievements")]
    public async Task Playlist(
        [Summary("Context")] [Autocomplete(typeof(ContextAutocompleteHandler))] ContextId contextId,
        [Summary("Type")] EPlaylistType filter = EPlaylistType.All,
        [Summary("Category")] [Autocomplete(typeof(CategoryAutocompleteHandler))] int? categoryId = null,
        [Summary("Level", "The checkpoint position in the main achievement line")] uint? achievementOrder = null,
        [Summary("User", "The user to get the playlists for (you if empty)")] IUser? user = null,
        [Summary("Visibility")] EDisplayChoice displayChoice = EDisplayChoice.Visible)
    {
        using var publicClient =
            displayChoice.ToEphemeral() ? null : GuildSaberClient.GetNonAuthenticatedClient(Services);
        var client = publicClient ?? Client.Value;
        var (player, guildExtended, achievementsResult) = await (
            DeferAsync(ephemeral: displayChoice.ToEphemeral()),
            GetPlayerAsync(user).AsTask(),
            GetGuildExtendedAsync().AsTask(),
            client.Achievements.GetByContextIdAsync(contextId)
        ).WhenAll();

        if (!guildExtended.Contexts.Any(x => x.Id == contextId))
        {
            await FollowupAsync(
                embed: GetPlaylistCommand.BuildErrorEmbed("That context is unavailable in this server."));
            return;
        }

        if (achievementsResult.IsFailure)
        {
            await FollowupAsync(embed: GetPlaylistCommand.BuildErrorEmbed(achievementsResult.Error));
            return;
        }

        var mapAchievements = (achievementsResult.Value ?? []).Where(PlaylistUtilities.HasPlaylist)
            .Where(x => categoryId is null || x.Requirement is AchievementRequests.Requirement.Pass pass &&
                pass.CategoryFilter.CategoryIds.Contains(new CategoryId(categoryId.Value)))
            .ToArray();
        if (mapAchievements.Length == 0)
        {
            await FollowupAsync(
                embed: GetPlaylistCommand.BuildErrorEmbed(
                    "No map-based achievements found for the given context or category."));
            return;
        }

        await using var memoryStream = new MemoryStream();

        if (achievementOrder is { } position)
        {
            var catalog = (await client.Achievements.GetLinesAsync(contextId)).Unwrap();
            var line = catalog?.MainLineId is { } lineId
                ? (await client.Achievements.GetLineAsync(contextId, lineId)).Unwrap()
                : null;
            var achievement = line is not null && position > 0 && position <= line.Checkpoints.Length &&
                              line.Checkpoints[(int)position - 1] is Checkpoint.Visible checkpoint
                ? mapAchievements.FirstOrDefault(x => x.Id == checkpoint.Achievement.Id)
                : null;
            if (achievement is null)
            {
                await FollowupAsync(embed: GetPlaylistCommand.BuildErrorEmbed(
                    $"Level {achievementOrder} has no map playlist in this context or category."));
                return;
            }

            var playlistResult = await client.Playlists.GetByAchievementIdAsync(
                achievement.Id, (PlaylistRequests.PlaylistFilter)filter, player.Id);
            if (playlistResult.GetValueOrDefault() is not { } playlist)
            {
                await FollowupAsync(embed: GetPlaylistCommand.BuildErrorEmbed(
                    playlistResult.IsFailure ? playlistResult.Error : "This achievement no longer has a playlist."));
                return;
            }

            await client.Playlists.WriteToStream(memoryStream, playlist);

            var fileName = PlaylistUtilities.GetPlaylistFileName(achievement, guildExtended);
            await FollowupWithFileAsync(memoryStream, fileName, filter switch
            {
                EPlaylistType.All => "Playlist generated.",
                EPlaylistType.HidePassed
                    => $"Playlist containing only unpassed songs of {user?.Username ?? Context.User.Username} generated.",
                EPlaylistType.HidePassedAndPending
                    => $"Playlist containing only unpassed and non-pending songs of {user?.Username ?? Context.User.Username} generated.",
                _ => throw new UnreachableException()
            });
            return;
        }

        // All achievements requested
        if (!(await client.Playlists.GetAsync(mapAchievements, (PlaylistRequests.PlaylistFilter)filter,
                player.Id))
            .TryGetValue(out var achievementsWithPlaylists, out var playlistsError))
        {
            await FollowupAsync(embed: GetPlaylistCommand.BuildErrorEmbed(playlistsError));
            return;
        }

        await client.Playlists.WritePlaylistArchiveToStreamAsync(memoryStream, achievementsWithPlaylists,
            guildExtended);

        var archiveName = PlaylistUtilities.GetPlaylistArchiveName(guildExtended, contextId, categoryId);
        await FollowupWithFileAsync(memoryStream, archiveName, filter switch
        {
            EPlaylistType.All => "Playlists generated.",
            EPlaylistType.HidePassed
                => $"Playlists containing only unpassed songs of {user?.Username ?? Context.User.Username} generated.",
            EPlaylistType.HidePassedAndPending
                => $"Playlists containing only unpassed and non-pending songs of {user?.Username ?? Context.User.Username} generated.",
            _ => throw new UnreachableException()
        });
    }
}

file static class GetPlaylistCommand
{
    public static Embed BuildErrorEmbed(string message)
        => new EmbedBuilder
        {
            Title = "Playlist Generation Failed",
            Color = Color.DarkOrange,
            Description = message
        }.Build();
}