using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Auth.Sessions;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Auth;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MyCSharp.HttpUserAgentParser.AspNetCore;
using Npgsql;
using static GuildSaber.Api.Features.Auth.Sessions.SessionTokenService;

namespace GuildSaber.Api.Features.Auth.CubeCommunity;

internal sealed class CubeCommunitySignInService(
    SessionService sessions,
    SessionCookieService sessionCookieService,
    IOptions<ManagerSettings> managerSettings,
    IOptions<CubeCommunityAuthSettings> cubeCommunitySettings,
    IHttpUserAgentParserAccessor userAgentParser,
    ServerDbContext dbContext,
    PlatformPlayerLookup playerLookup,
    TimeProvider timeProvider,
    IBackgroundTaskQueue taskQueue,
    IServiceScopeFactory scopeFactory)
{
    internal readonly record struct SignInTicket(UuidV7 Id, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt);
    internal readonly record struct RefreshSession(PlayerId PlayerId, UuidV7 SessionId);

    private readonly record struct SignIn(
        PlayerId PlayerId,
        SessionTokenInfo? Session,
        BeatLeaderId? BeatLeaderId,
        bool BeatLeaderChanged,
        ScoreSaberId? NewScoreSaberId);

    public Task<UnitResult<SignInError>> SignInAsync(
        CubeCommunityIdentity identity, SignInTicket ticket, RefreshSession? refresh,
        HttpContext httpContext, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
                (service: this, identity, ticket, refresh, client: refresh is null ? GetClient(httpContext) : null),
                static (state, cancellationToken) => state.service.SignInCoreAsync(
                    state.identity, state.ticket, state.refresh, state.client, cancellationToken), token)
            .Tap(result =>
            {
                if (result.Session is { } session)
                    sessionCookieService.Append(httpContext.Response, session.Token, session.ExpireAt);
            })
            .Tap(QueuePlayerUpdatesAsync)
            .Bind(_ => UnitResult.Success<SignInError>());

    private SessionClient? GetClient(HttpContext context)
        => userAgentParser.Get(context) is { } agent
            ? new SessionClient(agent.Name ?? "Unknown", agent.Version ?? "Unknown", agent.Platform?.Name ?? "Unknown")
            : null;

    private async Task<Result<SignIn, SignInError>> SignInCoreAsync(
        CubeCommunityIdentity identity, SignInTicket ticket, RefreshSession? refresh,
        SessionClient? client, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(token);

        // Unclaimed IDs have no player row to lock.
        await dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({identity.Subject.ToString()}, 0))", token);
        if (identity.Accounts.DiscordId is { } discord)
            await dbContext.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(1, hashtext({discord.ToString()}))", token);

        var now = timeProvider.GetUtcNow();

        if (ticket.ExpiresAt <= now)
            return new SignInError.InvalidIdentity();

        if (refresh is { } current && !await sessions.LockActiveAsync(current.PlayerId, current.SessionId, token))
            return new SignInError.SessionChanged();

        var players = await LockPlayersAsync(identity, token);
        var player = players.SingleOrDefault(x => x.CubeCommunityId == identity.Subject);

        if (refresh is { } target && player?.Id != target.PlayerId)
            return new SignInError.ProfileMismatch();
        if (player is null && !cubeCommunitySettings.Value.AllowRegistration)
            return new SignInError.RegistrationDisabled();

        var previous = player?.LinkedAccounts ?? default;
        var resolved = identity.ResolveAccounts(previous);
        var isManager = identity.VerifiedSteamId is { } steamId
                        && managerSettings.Value.SteamIds.Contains(steamId.ToString());
        var changesAccess = previous != resolved || player?.IsManager != isManager;

        if (!await TryConsumeTicketAsync(ticket, identity, changesAccess, token))
            return new SignInError.InvalidIdentity();

        if (players.SingleOrDefault(x => x.CubeCommunityId != identity.Subject) is { } former)
            former.LinkedAccounts = former.LinkedAccounts with { DiscordId = null };

        player = UpdatePlayer(player, identity, resolved, isManager, now);
        SessionTokenInfo? session = null;

        try
        {
            await dbContext.SaveChangesAsync(token);
            if (refresh is null)
            {
                if (client is not { } browser)
                    return new SignInError.InvalidIdentity();
                if (!(await sessions.TryCreateAsync(player.Id, browser, token)).TryGetValue(out var created))
                    return new SignInError.TooManySessions();

                session = created;
            }

            await dbContext.ConsumedCubeCommunityTickets
                .Where(x => x.ExpiresAt <= now)
                .ExecuteDeleteAsync(token);
            await transaction.CommitAsync(token);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new SignInError.AccountChanged();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException postgres
                                                  && postgres.IsGameAccountConflict)
        {
            return new SignInError.GameAccountInUse();
        }

        playerLookup.Invalidate(previous, resolved);

        var accounts = identity.Accounts;

        return new SignIn(player.Id, session, accounts.BeatLeaderId, accounts.BeatLeaderId != previous.BeatLeaderId,
            accounts.ScoreSaberId != previous.ScoreSaberId ? accounts.ScoreSaberId : null);
    }

    private async Task<bool> TryConsumeTicketAsync(
        SignInTicket ticket, CubeCommunityIdentity identity, bool changesAccess, CancellationToken token)
    {
        var subject = identity.Subject;
        var discord = identity.Accounts.DiscordId;

        // Equal issue times cannot establish which account change came last.
        var superseded = await dbContext.ConsumedCubeCommunityTickets
            .AnyAsync(x =>
                    x.Id == ticket.Id
                    || x.Subject == subject
                    && (x.IssuedAt > ticket.IssuedAt || changesAccess && x.IssuedAt == ticket.IssuedAt)
                    || discord != null && x.DiscordId != null && x.IssuedAt >= ticket.IssuedAt
                    && (x.Subject == subject && x.DiscordId != discord
                        || x.DiscordId == discord && x.Subject != subject),
                token);

        if (superseded) return false;

        dbContext.ConsumedCubeCommunityTickets.Add(
            new ConsumedCubeCommunityTicket(ticket.Id, ticket.IssuedAt, ticket.ExpiresAt, subject, discord));
        return true;
    }

    private Task<List<Player>> LockPlayersAsync(CubeCommunityIdentity identity, CancellationToken token)
    {
        // Lock by player ID to prevent deadlocks between opposite Discord transfers.
        const string sql = $$"""
                             SELECT * FROM "{{nameof(ServerDbContext.Players)}}"
                             WHERE "{{nameof(Player.CubeCommunityId)}}" = {0} OR "LinkedAccounts_DiscordId" = {1}
                             ORDER BY "{{nameof(Player.Id)}}" FOR UPDATE
                             """;

        return dbContext.Players
            .FromSql(FormattableStringFactory.Create(sql, identity.Subject.ToString(),
                (ulong?)identity.Accounts.DiscordId))
            .AsTracking()
            .ToListAsync(token);
    }

    private Player UpdatePlayer(
        Player? player, CubeCommunityIdentity identity, PlayerLinkedAccounts accounts, bool isManager,
        DateTimeOffset now)
    {
        if (player is null)
        {
            player = new Player
            {
                CubeCommunityId = identity.Subject,
                Info = new PlayerInfo("Player", "https://cdn.discordapp.com/embed/avatars/0.png", "", now),
                LinkedAccounts = accounts,
                SubscriptionInfo = default,
                Platform = identity.Platform
            };
            dbContext.Players.Add(player);
        }

        player.Info = player.Info with
        {
            Username = identity.Username ?? player.Info.Username,
            AvatarUrl = identity.AvatarUrl ?? player.Info.AvatarUrl
        };
        player.LinkedAccounts = accounts;
        if (identity.Platform != Player.EPlatform.Unknown)
            player.Platform = identity.Platform;
        player.IsManager = isManager;

        return player;
    }

    private async Task QueuePlayerUpdatesAsync(SignIn result)
    {
        var scopes = scopeFactory;
        var playerId = result.PlayerId;
        var beatLeaderChanged = result.BeatLeaderChanged;

        if (result.BeatLeaderId is { } beatLeaderId)
            await taskQueue.QueueBackgroundWorkItemAsync(async token =>
            {
                await using var scope = scopes.CreateAsyncScope();

                await scope.ServiceProvider.GetRequiredService<BeatLeaderProfilePipeline>()
                    .ExecuteAsync(playerId, beatLeaderId, beatLeaderChanged, token);
            });

        if (result.NewScoreSaberId is { } scoreSaberId)
            await taskQueue.QueueBackgroundWorkItemAsync(async token =>
            {
                await using var scope = scopes.CreateAsyncScope();

                await scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>()
                    .ImportScoreSaberScoresAsync(playerId, scoreSaberId, token);
            });
    }
}

internal closed record SignInError
{
    public sealed record InvalidIdentity : SignInError;
    public sealed record GameAccountRequired : SignInError;
    public sealed record GameAccountInUse : SignInError;
    public sealed record ProfileMismatch : SignInError;
    public sealed record ConflictingLinks : SignInError;
    public sealed record AccountChanged : SignInError;
    public sealed record RegistrationDisabled : SignInError;
    public sealed record SessionChanged : SignInError;
    public sealed record TooManySessions : SignInError;
}