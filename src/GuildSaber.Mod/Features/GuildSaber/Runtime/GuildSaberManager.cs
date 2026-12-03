using System;
using System.Collections.Immutable;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using IPA.Utilities;
using OculusStudios.Platform.Core;
using Zenject;
using static GuildSaber.Api.Features.Guilds.Members.ContextStats.Http.ContextStatResponses;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;
using static GuildSaber.Api.Features.Players.Http.PlayerResponses;
using static GuildSaber.Mod.Features.GuildSaber.Runtime.GuildSaberRuntimeState;

namespace GuildSaber.Mod.Features.GuildSaber.Runtime;

public sealed class GuildSaberManager(
    Func<GuildSaberClient> getClient,
    GuildSaberConfig config,
    IPlatform platform,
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
        if (!BeatLeaderId.TryCreate(platform.user.userId).TryGetValue(out var beatLeaderId, out var parseError))
            return new Failed($"Failed to identify the local BeatLeader player: {parseError}");

        if (!(await client.Players.LookupPlayerIdByBeatLeaderIdAsync(beatLeaderId, token))
            .TryGetValue(out var playerId, out var lookupError))
            return new Failed(lookupError);
        if (playerId is null)
            return new AccountRequired(beatLeaderId);

        if (!(await client.Players.GetExtendedByIdAsync(playerId.Value, token))
                .TryGetValue(out var player, out var playerError) || player is null)
            return new Failed(playerError ?? "GuildSaber returned no player data.");

        var guildResults = (await Task.WhenAll(player.Members
            .Select(member => new GuildId(member.GuildId)).Distinct()
            .Select(id => client.Guilds.GetExtendedByIdAsync(id, token)))).Reduce();
        if (!guildResults.TryGetValue(out var guilds, out var error))
            return new Failed(error);

        var available = guilds.OfType<GuildResponses.GuildExtended>()
            .Where(guild => guild.Contexts.Length > 0).ToImmutableArray();
        if (available.IsEmpty)
            return player.Members.Length == 0
                ? new NoGuilds()
                : new Failed("None of the player's guilds have a selectable context.");

        var savedGuild = config.GetSavedGuild();
        var selected = available.FirstOrDefault(guild => guild.Guild.Id == savedGuild) ?? available[0];
        return await LoadSelectionAsync(client, player, available, selected.Guild.Id, GetPreferredContext(selected),
            token);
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
            getClient(), previous.PlayerExtended, previous.AvailableGuilds, guildId, contextId, token), previous);
    }

    private static async Task<GuildSaberRuntimeState> LoadSelectionAsync(
        GuildSaberClient client, PlayerExtended player, ImmutableArray<GuildResponses.GuildExtended> guilds,
        GuildId guildId, ContextId contextId, CancellationToken token)
    {
        var result = await FetchMemberStatsAsync(client, player.Player.Id, contextId, token);
        return result.TryGetValue(out var stats, out var error)
            ? new Ready(new GuildSaberSnapshot(player, guilds, guildId, contextId, stats.Progress, stats.Context))
            : new Failed(error);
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
            var (statsResult, playerResult) = await (
                FetchMemberStatsAsync(client, snapshot.PlayerId, snapshot.CurrentContextId, token),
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

            if (!statsResult.TryGetValue(out var stats, out var statsError))
            {
                logger.Warn(statsError);
                return false;
            }

            Publish(new Ready(snapshot with
            {
                PlayerExtended = player,
                AchievementProgress = stats.Progress,
                ContextStats = stats.Context
            }));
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

    private static async Task<Result<MemberStats>> FetchMemberStatsAsync(
        GuildSaberClient client, PlayerId playerId, ContextId contextId, CancellationToken token)
    {
        var (progressResult, contextStatsResult) = await (
            client.AchievementStats.GetByPlayerIdAsync(playerId, contextId, token),
            client.ContextStats.GetByPlayerIdAsync(playerId, contextId, token)
        ).WhenAll();
        if (!progressResult.TryGetValue(out var progress, out var progressError) || progress is null)
            return Result.Failure<MemberStats>(progressError ??
                                               "No achievement progress was returned for this member.");
        if (!contextStatsResult.TryGetValue(out var context, out var contextError) || context is null)
            return Result.Failure<MemberStats>(contextError ?? "No context stats were returned for this member.");
        return new MemberStats(progress, context.Value);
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