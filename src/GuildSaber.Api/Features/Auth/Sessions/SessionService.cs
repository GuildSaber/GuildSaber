using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Auth;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static GuildSaber.Api.Features.Auth.Sessions.SessionTokenService;

namespace GuildSaber.Api.Features.Auth.Sessions;

internal readonly record struct SessionClient(string Browser, string BrowserVersion, string Platform);

internal sealed class SessionService(
    ServerDbContext dbContext,
    SessionTokenService tokens,
    SessionValidator validator,
    IOptions<SessionSettings> settings,
    TimeProvider timeProvider)
{
    // The session limit relies on the caller's per-player sign-in lock.
    public async Task<Maybe<SessionTokenInfo>> TryCreateAsync(
        PlayerId playerId, SessionClient client, CancellationToken token)
    {
        var now = timeProvider.GetUtcNow();
        var count = await ActiveSessions(playerId, now).CountAsync(token);

        if (count >= settings.Value.MaxSessionCount)
            return Maybe<SessionTokenInfo>.None;

        var session = tokens.CreateToken(settings.Value.ExpireAfter);

        dbContext.Sessions.Add(new Session
        {
            SessionId = session.Identifier,
            PlayerId = playerId,
            IssuedAt = session.IssuedAt,
            ExpiresAt = session.ExpireAt,
            Browser = client.Browser,
            BrowserVersion = client.BrowserVersion,
            Platform = client.Platform,
            IsValid = true
        });
        await dbContext.SaveChangesAsync(token);
        return session;
    }

    public Task<bool> LockActiveAsync(PlayerId playerId, UuidV7 sessionId, CancellationToken token)
    {
        const string sql = $$"""
                             SELECT * FROM "{{nameof(ServerDbContext.Sessions)}}"
                             WHERE "{{nameof(Session.SessionId)}}" = {0} FOR SHARE
                             """;
        var now = timeProvider.GetUtcNow();

        return dbContext.Sessions
            .FromSql(FormattableStringFactory.Create(sql, (Guid)sessionId))
            .AnyAsync(x => x.PlayerId == playerId && x.IsValid && x.ExpiresAt > now, token);
    }

    public async Task InvalidateAsync(UuidV7 sessionId, CancellationToken token)
    {
        await dbContext.Sessions
            .Where(x => x.SessionId == sessionId && x.IsValid)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsValid, false), token);

        await validator.ClearCacheAsync(sessionId);
    }

    public async Task InvalidateAllAsync(PlayerId playerId, CancellationToken token)
    {
        var sessions = ActiveSessions(playerId, timeProvider.GetUtcNow());
        var ids = await sessions
            .Select(x => x.SessionId)
            .ToListAsync(token);

        if (ids.Count == 0) return;

        // A concurrent login could add a session whose cache entry we would miss.
        await sessions
            .Where(x => ids.Contains(x.SessionId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.IsValid, false), token);

        foreach (var id in ids)
            await validator.ClearCacheAsync(id);
    }

    private IQueryable<Session> ActiveSessions(PlayerId playerId, DateTimeOffset now)
        => dbContext.Sessions.Where(x => x.PlayerId == playerId && x.IsValid && x.ExpiresAt > now);
}