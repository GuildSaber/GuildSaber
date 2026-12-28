using System;
using System.Collections.Immutable;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.CSharpClient;
using IPA.Utilities;
using Zenject;
using static GuildSaber.Api.Features.Guilds.Members.ContextStats.Http.ContextStatResponses;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;
using static GuildSaber.Api.Features.Players.Http.PlayerResponses;
using static GuildSaber.Mod.Features.GuildSaber.Runtime.GuildSaberRuntimeState;
#if LEGACY_PLATFORM_API
using PlatformUserSource = IPlatformUserModel;
#else
using PlatformUserSource = OculusStudios.Platform.Core.IPlatform;
#endif

namespace GuildSaber.Mod.Features.GuildSaber.Runtime;

public sealed class GuildSaberManager(
    Func<GuildSaberClient> getClient,
    GuildSaberConfig config,
    PlatformUserSource platform,
    Logger logger
) : IInitializable, IDisposable
{
    // Zenject owns the lifetime. State notifications and selection changes run on the Unity thread.
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _activeTransition;
    private int _refreshVersion;

    public GuildSaberRuntimeState State { get; private set; } = new Loading();
    public event Action<GuildSaberRuntimeState>? StateChanged;

    private sealed record MemberStats(MemberAchievementProgress Progress, MemberContextStat Context);

    void IInitializable.Initialize() => _ = ReInitializeAsync();

    public void Dispose()
    {
        if (_lifetime.IsCancellationRequested) return;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    internal async Task SelectServerAsync(GuildSaberServer server)
    {
        await UnityGame.SwitchToMainThreadAsync();
        if (_lifetime.IsCancellationRequested || config.Server == server) return;

        if (server.Environment == ApiEnv.Custom) config.CustomApiUrl = server.CustomApiUrl;
        config.ApiEnv = server.Environment;
        await ReInitializeAsync();
    }

    public Task ReInitializeAsync() => RunTransitionAsync(token => config.Server is null
        ? Task.FromResult<GuildSaberRuntimeState>(new Failed("Choose a valid API server in GuildSaber settings."))
        : LoadInitialStateAsync(getClient(), token));

    private async Task<GuildSaberRuntimeState> LoadInitialStateAsync(GuildSaberClient client, CancellationToken token)
    {
#if LEGACY_PLATFORM_API
        var user = await platform.GetUserInfo(token);
        token.ThrowIfCancellationRequested();
        var account = PlatformAccountId.TryParse(user.platformUserId);
#else
        var account = PlatformAccountId.TryCreate(platform.user.userId);
#endif
        if (!account.TryGetValue(out var platformId))
            return new Failed("Unable to identify your game platform account.");

        if (!(await client.Players.LookupPlayerIdByPlatformAccountIdAsync(platformId, token))
            .TryGetValue(out var playerId, out var lookupError))
            return new Failed(lookupError);
        if (playerId is null)
            return new AccountRequired(platformId);

        if (!(await client.Players.GetExtendedByIdAsync(playerId.Value, token))
                .TryGetValue(out var player, out var playerError) || player is null)
            return new Failed(playerError ?? "GuildSaber returned no player data.");

        if (!(await client.Guilds.GetExtendedByIdsAsync(player.Members.Select(member => member.GuildId), token))
            .TryGetValue(out var guilds, out var error))
            return new Failed(error);

        var available = guilds.OfType<GuildResponses.GuildExtended>()
            .Where(guild => guild.Contexts.Length > 0).ToImmutableArray();

        if (available.IsEmpty)
            return player.Members.Length == 0
                ? new NoGuilds()
                : new Failed("None of the player's guilds have a selectable context.");

        var savedGuild = config.GetSavedGuild();
        var selected = available.FirstOrDefault(guild => guild.Guild.Id == savedGuild) ?? available[0];

        return await LoadSelectionAsync(client, player, available, selected, GetPreferredContext(selected), token);
    }

    public Task SelectGuildAsync(GuildId guildId) => SelectContextAsync(guildId, null);

    public Task SelectGuildAsync(GuildId guildId, ContextId contextId) => SelectContextAsync(guildId, contextId);

    private ContextId GetPreferredContext(GuildResponses.GuildExtended guild)
        => config.GetSavedContext(guild.Guild.Id) is { } saved && guild.Contexts.Any(x => x.Id == saved)
            ? saved
            : guild.Contexts[0].Id;

    private async Task SelectContextAsync(GuildId guildId, ContextId? requestedContext)
    {
        await UnityGame.SwitchToMainThreadAsync();
        var previous = State switch
        {
            Ready(var snapshot) => snapshot,
            Loading(var snapshot) => snapshot,
            _ => null
        };
        if (_lifetime.IsCancellationRequested || previous is null) return;
        var guild = previous.AvailableGuilds.FirstOrDefault(x => x.Guild.Id == guildId);
        if (guild is null || requestedContext is { } requested && guild.Contexts.All(x => x.Id != requested))
            return;

        // Selecting a guild refreshes its saved context. Only reselecting a context in the dropdown is a no-op.
        if (State is Ready && previous.CurrentGuildExtended.Guild.Id == guildId
                           && previous.CurrentContextId == requestedContext)
            return;

        var contextId = requestedContext ?? GetPreferredContext(guild);
        // Remember a valid choice even when its first request fails, so Retry loads the requested context.
        config.RememberContext(guildId, contextId);
        await RunTransitionAsync(token => LoadSelectionAsync(
            getClient(), previous.PlayerExtended, previous.AvailableGuilds, guild, contextId, token), previous);
    }

    private static async Task<GuildSaberRuntimeState> LoadSelectionAsync(
        GuildSaberClient client, PlayerExtended player, ImmutableArray<GuildResponses.GuildExtended> guilds,
        GuildResponses.GuildExtended guild, ContextId contextId, CancellationToken token)
        => (await FetchSnapshotAsync(client, player, guilds, guild, contextId, token))
            .TryGetValue(out var snapshot, out var error)
                ? new Ready(snapshot)
                : new Failed(error);

    private static async Task<Result<GuildSaberSnapshot>> FetchSnapshotAsync(
        GuildSaberClient client, PlayerExtended player, ImmutableArray<GuildResponses.GuildExtended> guilds,
        GuildResponses.GuildExtended guild, ContextId contextId, CancellationToken token)
    {
        const string missing = "This context is no longer available for this member.";
        var guildId = guild.Guild.Id;
        var result = await FetchMemberStatsAsync(client, player.Player.Id, contextId, token);

        if (!result.TryGetValue(out var stats, out var error)) return Result.Failure<GuildSaberSnapshot>(error);

        if (stats is null)
        {
            // A deleted context leaves the guild membership intact. Only the default is guaranteed to survive.
            if (guild.Contexts.Any(x => x.Id == contextId && x.Type == GuildResponses.EContextType.Default))
                return Result.Failure<GuildSaberSnapshot>(missing);

            var lookup = await client.Guilds.GetExtendedByIdAsync(guildId, token);

            if (!lookup.TryGetValue(out var updated, out error) || updated is null)
                return Result.Failure<GuildSaberSnapshot>(error ?? missing);

            // The public guild response can briefly still list the deleted context.
            var contexts = updated.Contexts.Where(x => x.Id != contextId).ToArray();
            var fallback = Array.FindIndex(contexts, x => x.Type == GuildResponses.EContextType.Default);

            if (fallback < 0) return Result.Failure<GuildSaberSnapshot>(missing);

            guilds = guilds.Replace(guild, updated with { Contexts = contexts });
            contextId = contexts[fallback].Id;
            result = await FetchMemberStatsAsync(client, player.Player.Id, contextId, token);

            if (!result.TryGetValue(out stats, out error) || stats is null)
                return Result.Failure<GuildSaberSnapshot>(error ?? missing);
        }

        return new GuildSaberSnapshot(player, guilds, guildId, contextId, stats.Progress, stats.Context);
    }

    public async Task<bool> RefreshCurrentMemberStatsAsync()
    {
        await UnityGame.SwitchToMainThreadAsync();
        if (_lifetime.IsCancellationRequested || State is not Ready(var snapshot))
            return false;

        var version = ++_refreshVersion;
        var token = _lifetime.Token;
        try
        {
            var client = getClient();
            var (selection, playerResult) = await (
                FetchSnapshotAsync(client, snapshot.PlayerExtended, snapshot.AvailableGuilds,
                    snapshot.CurrentGuildExtended, snapshot.CurrentContextId, token),
                FetchPlayerForRefreshAsync(client, snapshot.PlayerId, token)
            ).WhenAll();

            if (token.IsCancellationRequested || version != _refreshVersion || State is not Ready(var current)
                || !ReferenceEquals(current, snapshot))
                return false;

            if (!playerResult.TryGetValue(out var player, out var error))
            {
                logger.Warn(error);
                player = snapshot.PlayerExtended;
            }
            else if (player is null || !player.Members.Select(x => x.GuildId).ToHashSet()
                         .SetEquals(snapshot.PlayerExtended.Members.Select(x => x.GuildId)))
            {
                await ReInitializeAsync();
                return State is Ready;
            }

            if (!selection.TryGetValue(out var refreshed, out var statsError))
            {
                logger.Warn(statsError);
                return false;
            }

            if (refreshed.CurrentContextId != snapshot.CurrentContextId)
                config.RememberContext(refreshed.CurrentGuildExtended.Guild.Id, refreshed.CurrentContextId);

            Publish(new Ready(refreshed with { PlayerExtended = player }));
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception exception)
        {
            logger.Error($"Failed to refresh GuildSaber member stats: {exception}");
            return false;
        }
    }

    private static async Task<Result<PlayerExtended?>> FetchPlayerForRefreshAsync(
        GuildSaberClient client, PlayerId playerId, CancellationToken token)
    {
        try
        {
            return await client.Players.GetExtendedByIdAsync(playerId, token);
        }
        catch (HttpRequestException exception)
        {
            return Result.Failure<PlayerExtended?>(exception.Message);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return Result.Failure<PlayerExtended?>("The player profile request timed out.");
        }
    }

    private static async Task<Result<MemberStats?>> FetchMemberStatsAsync(
        GuildSaberClient client, PlayerId playerId, ContextId contextId, CancellationToken token)
    {
        var (progressResult, contextStatsResult) = await (
            client.AchievementStats.GetByPlayerIdAsync(playerId, contextId, token),
            client.ContextStats.GetByPlayerIdAsync(playerId, contextId, token)
        ).WhenAll();

        if (!progressResult.TryGetValue(out var progress, out var progressError))
            return Result.Failure<MemberStats?>(progressError);
        if (!contextStatsResult.TryGetValue(out var context, out var contextError))
            return Result.Failure<MemberStats?>(contextError);

        return progress is null || context is null
            ? Result.Success<MemberStats?>(null)
            : new MemberStats(progress, context.Value);
    }

    private async Task RunTransitionAsync(Func<CancellationToken, Task<GuildSaberRuntimeState>> load,
                                          GuildSaberSnapshot? previous = null)
    {
        await UnityGame.SwitchToMainThreadAsync();
        if (_lifetime.IsCancellationRequested) return;

        _activeTransition?.Cancel();
        using var transition = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _activeTransition = transition;
        try
        {
            Publish(new Loading(previous));
            transition.Token.ThrowIfCancellationRequested();
            var state = await load(transition.Token);
            transition.Token.ThrowIfCancellationRequested();
            if (state is Ready(var snapshot))
                config.RememberContext(snapshot.CurrentGuildExtended.Guild.Id, snapshot.CurrentContextId);

            Publish(state);
        }
        catch (OperationCanceledException) when (transition.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (transition.IsCancellationRequested) return;
            logger.Error($"Unexpected GuildSaber runtime error: {exception}");
            Publish(new Failed("An unexpected error occurred while loading GuildSaber."));
        }
        finally
        {
            if (ReferenceEquals(_activeTransition, transition)) _activeTransition = null;
        }
    }

    private void Publish(GuildSaberRuntimeState state)
    {
        State = state;
        StateChanged?.Invoke(state);
    }
}