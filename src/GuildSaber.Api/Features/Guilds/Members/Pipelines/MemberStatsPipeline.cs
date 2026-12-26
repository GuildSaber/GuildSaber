using System.Data;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Guilds.Members.Pipelines;

public sealed class MemberStatsPipeline(
    ServerDbContext dbContext,
    MemberPointStatsPipeline pointStatsPipeline,
    MemberAchievementStatsPipeline achievementStatsPipeline)
{
    private const int PlayerBatchSize = 128;
    private const int ContextBatchSize = 128;

    private const string LockMembersSql = $$"""
                                            SELECT "{{nameof(ContextMember.PlayerId)}}" FROM "{{nameof(ServerDbContext.ContextMembers)}}"
                                            WHERE "{{nameof(ContextMember.GuildId)}}" = {0}
                                              AND "{{nameof(ContextMember.ContextId)}}" = {1}
                                              AND "{{nameof(ContextMember.PlayerId)}}" = ANY({2})
                                            ORDER BY "{{nameof(ContextMember.PlayerId)}}"
                                            FOR UPDATE
                                            """;

    // Overlapping refreshes must lock the same member rows in the same order.
    internal static Task<PlayerId[]> LockMembersAsync(
        ServerDbContext dbContext, GuildId guildId, ContextId contextId, PlayerId[] playerIds, CancellationToken token)
        => dbContext.ContextMembers
            .FromSqlRaw(LockMembersSql, guildId.Value, contextId.Value,
                Array.ConvertAll(playerIds, static id => id.Value))
            .Select(x => x.PlayerId)
            .ToArrayAsync(token);

    internal Task RefreshAsync(PlayerId playerId, Context context, CancellationToken token)
        => RefreshAsync(playerId, MemberStatsContext.From(context), token);

    internal Task RefreshAsync(PlayerId playerId, MemberStatsContext context, CancellationToken token)
        => RefreshAsync([playerId], context, token);

    // One locked, consistent snapshot for the player's weighted totals, passes and XP.
    private Task RefreshAsync(PlayerId[] players, MemberStatsContext context, CancellationToken token)
    {
        return dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (dbContext, players, context, pointStatsPipeline, achievementStatsPipeline), static async (state, token) =>
            {
                var (db, players, context, points, achievements) = state;

                await using var transaction =
                    await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
                var locked = await LockMembersAsync(db, context.GuildId, context.Id, players, token);

                if (locked.Length == 0) return;
                await points.RecalculateLockedAsync(locked, context, false, token);
                await achievements.RecalculateLockedAsync(locked, context.GuildId, context.Id, token);
                await transaction.CommitAsync(token);
            }, token);
    }

    public Task ExecuteAsync(
        Context context, IQueryable<PlayerId> candidates, bool refreshAchievements = true, bool refreshPoints = true,
        CancellationToken token = default)
    {
        var scope = refreshPoints
            ? MemberStatsContext.From(context)
            : new MemberStatsContext(context.GuildId, context.Id, []);

        return ExecuteAsync(scope, candidates, refreshAchievements, refreshPoints, token);
    }

    internal async Task ExecuteAsync(
        MemberStatsContext context, IQueryable<PlayerId> candidates, bool refreshAchievements = true,
        bool refreshPoints = true, CancellationToken token = default)
    {
        var cursor = 0;

        while (true)
        {
            var boundary = new PlayerId(cursor);

            var players = await candidates
                .Where(x => x > boundary)
                .OrderBy(x => x)
                .Take(PlayerBatchSize)
                .ToArrayAsync(token);

            if (players.Length == 0)
                break;

            if (refreshPoints && refreshAchievements)
                await RefreshAsync(players, context, token);
            else if (refreshPoints)
                await pointStatsPipeline.ExecuteBatchAsync(players, context, token);
            else if (refreshAchievements)
                await achievementStatsPipeline.ExecuteBatchAsync(players, context.GuildId, context.Id, token);

            dbContext.ChangeTracker.Clear();

            if (players.Length < PlayerBatchSize) break;
            cursor = players[^1].Value;
        }
    }

    public async Task RecalculateForPointAsync(PointId pointId, ContextId? contextId, CancellationToken token)
    {
        var cursor = 0;

        while (true)
        {
            var boundary = new ContextId(cursor);

            var contexts = await dbContext.Contexts
                .Where(x =>
                    x.Id > boundary
                    && (contextId == null || x.Id == contextId)
                    && x.Points.Any(p => p.Id == pointId))
                .OrderBy(x => x.Id)
                .Take(ContextBatchSize)
                .Select(MemberStatsContext.Project(pointId))
                .ToArrayAsync(token);

            if (contexts.Length == 0)
                break;

            foreach (var context in contexts)
            {
                var players = dbContext.ContextMembers
                    .Where(x =>
                        x.ContextId == context.Id
                        && (dbContext.RankedScores.Any(s =>
                                s.ContextId == context.Id
                                && s.PointId == pointId
                                && s.PlayerId == x.PlayerId)
                            || dbContext.MemberPointStats.Any(s =>
                                s.ContextId == context.Id
                                && s.PointId == pointId
                                && s.PlayerId == x.PlayerId)))
                    .Select(x => x.PlayerId);

                await ExecuteAsync(context, players, token: token);
            }

            if (contexts.Length < ContextBatchSize) break;
            cursor = contexts[^1].Id.Value;
        }
    }
}