using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.Server.Scores;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GuildSaber.Api.Features.Players;

internal static class PlayerQueries
{
    private static readonly PlatformLookup _steam = new((player, id)
        => player.LinkedAccounts.SteamId == id
           || player.LinkedAccounts.BeatLeaderId == id
           || player.LinkedAccounts.ScoreSaberId == id);

    private static readonly PlatformLookup _metaPC = new((player, id)
        => player.LinkedAccounts.MetaPCId == id
           || player.LinkedAccounts.BeatLeaderId == id
           || player.LinkedAccounts.ScoreSaberId == id);

    private static readonly PlatformLookup _beatLeaderNative = new((player, id)
        => player.LinkedAccounts.BeatLeaderNativeId == id || player.LinkedAccounts.BeatLeaderId == id);

    private static readonly PlatformLookup _scoreSaberNative = new((player, id)
        => player.LinkedAccounts.ScoreSaberNativeId == id);

    // The indexed fields use different strong types but share one numeric SQL parameter.
    private sealed class PlatformLookup(Expression<Func<Player, ulong, bool>> matches)
    {
        public readonly Func<ServerDbContext, ulong, CancellationToken, Task<PlayerId?>> FindAsync =
            EF.CompileAsyncQuery((ServerDbContext db, ulong id, CancellationToken token) => db.Players
                .Where(player => matches.Invoke(player, id))
                .Select(player => (PlayerId?)player.Id)
                .FirstOrDefault());

        public Task<bool> IsOwnerAsync(IQueryable<Player> players, ulong id, CancellationToken token)
            => players.AnyAsync(player => matches.Invoke(player, id), token);
    }

    private static PlatformLookup Lookup(PlatformAccountId id) => id.Kind switch
    {
        PlatformAccountId.Platform.Steam => _steam,
        PlatformAccountId.Platform.MetaPC => _metaPC,
        PlatformAccountId.Platform.BeatLeaderNative => _beatLeaderNative,
        PlatformAccountId.Platform.ScoreSaberNative => _scoreSaberNative,
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    extension(PostgresException exception)
    {
        public bool IsGameAccountConflict => exception is
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "IX_Players_LinkedAccounts_BeatLeaderId"
                                or "IX_Players_LinkedAccounts_ScoreSaberId"
                                or "IX_Players_LinkedAccounts_SteamId"
                                or "IX_Players_LinkedAccounts_MetaPCId"
                                or "IX_Players_LinkedAccounts_BeatLeaderNativeId"
                                or "IX_Players_LinkedAccounts_ScoreSaberNativeId"
            } or
            {
                SqlState: PostgresErrorCodes.ExclusionViolation,
                ConstraintName: "EX_Players_SteamId" or "EX_Players_MetaPCId" or "EX_Players_BeatLeaderNativeId"
            };
    }

    extension(ServerDbContext db)
    {
        public Task<PlayerId?> FindByPlatformAsync(PlatformAccountId id, CancellationToken token)
            => Lookup(id).FindAsync(db, id, token);

        // A relink must wait until the score or membership write commits.
        public IQueryable<Player> LockedPlayer(PlayerId playerId)
        {
            const string sql = $$"""
                                 SELECT * FROM "{{nameof(ServerDbContext.Players)}}"
                                 WHERE "{{nameof(Player.Id)}}" = {0} FOR SHARE
                                 """;

            return db.Players.FromSql(FormattableStringFactory.Create(sql, playerId.Value));
        }

        // A play committed while this lookup waited must be visible to the following duplicate check.
        public IQueryable<Player> LockedPlayerForImport(PlayerId playerId, IReadOnlyList<AbstractScore> scores)
        {
            if (scores[0] is BeatLeaderScore)
            {
                // A BeatLeader upload does not always have an ID. Serialize imports for this player.
                const string lockPlayer = $$"""
                                            SELECT * FROM "{{nameof(ServerDbContext.Players)}}"
                                            WHERE "{{nameof(Player.Id)}}" = {0} FOR NO KEY UPDATE
                                            """;

                return db.Players.FromSql(FormattableStringFactory.Create(lockPlayer, playerId.Value));
            }

            var ids = scores
                .Cast<ScoreSaberScore>()
                .Select(s => (int)s.ScoreSaberScoreId)
                .ToArray();
            const string sql = $$"""
                                 SELECT p.* FROM "{{nameof(ServerDbContext.Players)}}" p
                                 CROSS JOIN (
                                     SELECT count(*) FROM (
                                         SELECT pg_advisory_xact_lock(2, id) FROM unnest({1}) AS scores(id) ORDER BY id
                                     ) locks
                                 ) locked
                                 WHERE p."{{nameof(Player.Id)}}" = {0} FOR SHARE OF p
                                 """;

            return db.Players.FromSql(FormattableStringFactory.Create(sql, playerId.Value, ids));
        }
    }

    extension(IQueryable<Player> players)
    {
        public Task<PlayerId?> FindByDiscordAsync(DiscordId id, CancellationToken token)
            => players
                .Where(x => x.LinkedAccounts.DiscordId == id)
                .Select(x => (PlayerId?)x.Id)
                .FirstOrDefaultAsync(token);

        public Task<bool> OwnsPlatformAsync(PlatformAccountId id, CancellationToken token)
            => Lookup(id).IsOwnerAsync(players, id, token);
    }
}