using System.Globalization;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.CSharpClient;
using GuildSaber.CSharpClient.Routes.Guilds.Achievements.Playlists;
using GuildSaber.DiscordBot.Core.AutocompleteHandlers;
using GuildSaber.DiscordBot.Core.Extensions;
using Microsoft.Extensions.Caching.Hybrid;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.DiscordBot.Commands.Users;

public partial class UserModuleSlash
{
    public enum EProgressView { Line, Achievement, Lines, Achievements }

    public enum EProgressFilter { All, ToDo, Earned, Maps, IncompletePools, Xp, XpRewards, Milestones }

    [SlashCommand("progress", "See your next goal and find achievements or maps to work on")]
    public async Task Progress(
        [Summary("Context"), Autocomplete<ContextAutocompleteHandler>] ContextId contextId,
        [Summary("User", "The user to show progress for (you if empty)")] IUser? user = null,
        [Summary("Visibility")] EDisplayChoice displayChoice = EDisplayChoice.Visible)
    {
        var isPrivate = displayChoice.ToEphemeral();
        var (guild, player) = await (DeferAsync(ephemeral: isPrivate),
            GetGuildExtendedAsync().AsTask(), GetPlayerAsync(user).AsTask()).WhenAll();
        var view = new ProgressView(Context.User.Id, contextId, player.Id, EProgressView.Lines);
        var components =
            await ReadProgressViewAsync(view, player.PlayerInfo.Username, guild, isPrivate, openMain: true);
        await FollowupAsync(components: components, allowedMentions: AllowedMentions.None, ephemeral: isPrivate);
    }

    [ComponentInteraction("pg:*")]
    public async Task UpdateProgressViewAsync(string state)
    {
        if (await ReadProgressStateAsync(state) is { } view)
            await UpdateProgressAsync(view);
    }

    [ComponentInteraction("pg_pick:*")]
    public async Task SelectProgressItemAsync(string state, string[] values)
    {
        if (await ReadProgressStateAsync(state) is not { } view) return;

        if (values is not [var value] || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture,
                                          out var id)
                                      || id <= 0)
        {
            await RespondAsync("Select an available line or achievement.", ephemeral: true);
            return;
        }

        await UpdateProgressAsync(view.Kind == EProgressView.Lines
            ? view.OpenLine(new AchievementLineId(id))
            : view.OpenAchievement(new AchievementId(id)));
    }

    [ComponentInteraction("pg_filter:*")]
    public async Task FilterProgressAsync(string state, string[] values)
    {
        if (await ReadProgressStateAsync(state) is not { } view) return;

        if (values is [var value] && Enum.TryParse<EProgressFilter>(value, out var choice) && Enum.IsDefined(choice))
            await UpdateProgressAsync(view with { Page = 1, Filter = choice });
        else
            await RespondAsync("Select an available filter.", ephemeral: true);
    }

    [ComponentInteraction("pg_search:*")]
    public async Task ShowProgressSearchAsync(string state)
    {
        if (await ReadProgressStateAsync(state) is { } view)
            await RespondWithModalAsync<ProgressSearchModal>(view.CustomId("pg_find"));
    }

    [ModalInteraction("pg_find:*")]
    public async Task SearchProgressAsync(string state, ProgressSearchModal modal)
    {
        if (await ReadProgressStateAsync(state) is not { } view) return;

        var term = modal.Search.Trim();
        var key = term.Length == 0 ? ProgressView.NoSearch : Guid.NewGuid().ToString("N")[..12];
        if (term.Length > 0)
            await Cache.SetAsync(ProgressSearchCacheKey(view.OwnerId, key), term,
                new HybridCacheEntryOptions { Expiration = TimeSpan.FromMinutes(30) });

        await UpdateProgressAsync(view with { Page = 1, SearchKey = key });
    }

    private async ValueTask<ProgressView?> ReadProgressStateAsync(string state)
    {
        if (ProgressView.TryParse(state, out var view) && view.OwnerId == Context.User.Id)
            return view;

        await RespondAsync("Run /progress to open your own view.", ephemeral: true);
        return null;
    }

    [ComponentInteraction("pg_playlist:*,*,*,*,*")]
    public async Task DownloadProgressPlaylistAsync(
        ulong ownerId, ContextId contextId, PlayerId playerId, int achievementId,
        PlaylistRequests.PlaylistFilter filter)
    {
        if (Context.User.Id != ownerId)
        {
            await RespondAsync("Run /progress to open your own view.", ephemeral: true);
            return;
        }

        if (!Enum.IsDefined(filter) || Context.Interaction is not SocketMessageComponent interaction)
        {
            await RespondAsync("This playlist option is unavailable.", ephemeral: true);
            return;
        }

        var isPrivate = IsPrivateProgressMessage();
        await interaction.DeferLoadingAsync(ephemeral: true);
        var guild = await GetGuildExtendedAsync();
        if (!guild.Contexts.Any(context => context.Id == contextId))
        {
            await FollowupAsync("That context is unavailable in this server.", ephemeral: true);
            return;
        }

        using var publicClient = isPrivate ? null : GuildSaberClient.GetNonAuthenticatedClient(Services);
        var client = publicClient ?? Client.Value;
        var id = new AchievementId(achievementId);
        var achievement = await client.Achievements.GetViewAsync(id);
        if (achievement.GetValueOrDefault() is not { } definition
            || definition.ContextId != contextId || !PlaylistUtilities.HasPlaylist(definition))
        {
            await FollowupAsync("This achievement’s map playlist is unavailable.", ephemeral: true);
            return;
        }

        var result = await client.Playlists.GetByAchievementIdAsync(id, filter, playerId);
        if (result.GetValueOrDefault() is not { } playlist)
        {
            await FollowupAsync("Couldn’t download the playlist. Try again in a moment.", ephemeral: true);
            return;
        }

        if (playlist.Songs.Length == 0)
        {
            await FollowupAsync("There are no maps to download with that option.", ephemeral: true);
            return;
        }

        await using var file = new MemoryStream();
        await client.Playlists.WriteToStream(file, playlist);
        await FollowupWithFileAsync(file, PlaylistUtilities.GetPlaylistFileName(definition, guild),
            text: ProgressView.PlaylistLabel(filter), ephemeral: true, allowedMentions: AllowedMentions.None);
    }

    private async Task UpdateProgressAsync(ProgressView view)
    {
        var isPrivate = IsPrivateProgressMessage();
        var (guild, player) = await (DeferAsync(), GetGuildExtendedAsync().AsTask(),
            GetPlayerAsync(view.PlayerId).AsTask()).WhenAll();
        var components = await ReadProgressViewAsync(view, player.PlayerInfo.Username, guild, isPrivate);

        await ModifyOriginalResponseAsync(message =>
        {
            message.Flags = MessageFlags.ComponentsV2;
            message.AllowedMentions = AllowedMentions.None;
            message.Components = components;
        });
    }

    private bool IsPrivateProgressMessage() => Context.Interaction switch
    {
        SocketMessageComponent { Message.Flags: { } flags } => flags.HasFlag(MessageFlags.Ephemeral),
        SocketModal { Message.Flags: { } flags } => flags.HasFlag(MessageFlags.Ephemeral),
        _ => false
    };

    private static string ProgressSearchCacheKey(ulong ownerId, string key) => $"ProgressSearch_{ownerId}_{key}";

    private async ValueTask<Uri?> FindProgressCoverAsync(Uri cover)
        => await Cache.GetOrCreateAsync($"ProgressCover_{cover}", HttpClientFactory, async (factory, token) =>
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            using var client = factory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Head, cover);
            try
            {
                using var response = await client.SendAsync(request, timeout.Token);
                return response.IsSuccessStatusCode &&
                       response.Content.Headers.ContentType?.MediaType?.StartsWith(
                           "image/", StringComparison.OrdinalIgnoreCase) == true;
            }
            catch (HttpRequestException)
            {
                return false;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                return false;
            }
        }, new HybridCacheEntryOptions { Expiration = TimeSpan.FromSeconds(30) })
            ? cover
            : null;

    private async Task<MessageComponent> ReadProgressViewAsync(
        ProgressView view, string playerName, GuildResponses.GuildExtended guild, bool isPrivate, bool openMain = false)
    {
        var index = Array.FindIndex(guild.Contexts, context => context.Id == view.ContextId);
        if (index < 0)
            return new ComponentBuilderV2().WithTextDisplay("That context is unavailable in this server.").Build();

        using var publicClient = isPrivate ? null : GuildSaberClient.GetNonAuthenticatedClient(Services);
        var client = publicClient ?? Client.Value;
        var contextName = guild.Contexts[index].Info.Name;
        var categories = guild.Categories.Where(category => category.ContextId == view.ContextId).ToArray();
        var search = view.SearchKey == ProgressView.NoSearch
            ? null
            : await Cache.GetOrCreateAsync<string?>(ProgressSearchCacheKey(view.OwnerId, view.SearchKey),
                static _ => ValueTask.FromResult<string?>(null));

        if (view.Kind == EProgressView.Lines)
        {
            var result = await client.Achievements.GetLinesAsync(view.ContextId);
            if (result.IsFailure)
                return view.Unavailable(playerName, contextName, "Couldn’t load achievement lines.");

            var catalog = result.Value;
            if (openMain && catalog?.MainLineId is { } main)
                view = view.OpenLine(main);
            else if (openMain && catalog?.Lines.Length is null or 0)
                view = view.BrowseAll();
            else
                return view.Lines(playerName, contextName, catalog);
        }

        switch (view.Kind)
        {
            case EProgressView.Line:
                var lineResult = await client.AchievementStats.GetLineAsync(view.ContextId, view.PlayerId, view.LineId);
                if (lineResult.IsFailure)
                    return view.Unavailable(playerName, contextName, "Couldn’t load this line. Try again.");
                if (lineResult.Value is not { } line)
                    return view.Unavailable(playerName, contextName,
                        "This line is unavailable. Check that the player has joined this context.");

                if (view.Page > 0)
                    return view.Checkpoints(playerName, contextName, line, categories, search);

                var current = ProgressView.CurrentCheckpointIndex(line);
                var cover = current >= 0 && line.Checkpoints[current] is CheckpointProgress.Visible visible
                    ? await FindProgressCoverAsync(client.Achievements.GetCoverUrl(visible.Achievement.Id))
                    : null;
                cover ??= await FindProgressCoverAsync(client.Achievements.GetLineCoverUrl(line.Id));
                return view.Line(playerName, contextName, line, categories, current, cover);
            case EProgressView.Achievement:
                var (progress, definition) = await (
                    client.AchievementStats.GetAchievementAsync(view.ContextId, view.PlayerId, view.AchievementId),
                    client.Achievements.GetViewAsync(view.AchievementId)).WhenAll();
                return progress.GetValueOrDefault() is { } achievement
                    ? view.Achievement(playerName, contextName, achievement, definition.GetValueOrDefault(), categories,
                        await FindProgressCoverAsync(client.Achievements.GetCoverUrl(achievement.Achievement.Id)))
                    : view.Unavailable(playerName, contextName, "This achievement is no longer available.");
            case EProgressView.Achievements:
                var achievements = await client.AchievementStats.GetAchievementsAsync(view.ContextId, view.PlayerId);
                if (achievements.IsFailure)
                    return view.Unavailable(playerName, contextName, "Couldn’t load achievements. Try again.");
                if (achievements.Value is not { } items)
                    return view.Unavailable(playerName, contextName, "This player hasn’t joined the context.");
                if (view.Filter != EProgressFilter.XpRewards &&
                    !items.GroupBy(item => item.Achievement.Info.Name, StringComparer.OrdinalIgnoreCase)
                        .Any(group => group.Skip(1).Any()))
                    return view.Achievements(playerName, contextName, items, categories, search);

                var definitions = await client.Achievements.GetByContextIdAsync(view.ContextId);
                return definitions.TryGetValue(out var contextAchievements) || view.Filter != EProgressFilter.XpRewards
                    ? view.Achievements(playerName, contextName, items, categories, search, contextAchievements)
                    : view.Unavailable(playerName, contextName, "Couldn’t load XP rewards. Try again.");
            default:
                return view.Unavailable(playerName, contextName,
                    "Choose an achievement line or browse all achievements.");
        }
    }
}

public sealed class ProgressSearchModal : IModal
{
    public string Title => "Search achievements";

    [InputLabel("Achievement name")]
    [ModalTextInput("name", placeholder: "For example, Lvl 25 or Vibro", maxLength: 64)]
    public string Search { get; set; } = "";
}