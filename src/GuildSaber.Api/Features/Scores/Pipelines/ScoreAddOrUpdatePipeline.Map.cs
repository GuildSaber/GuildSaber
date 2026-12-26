using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.RankedScores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Scores.Pipelines;

public sealed partial class ScoreAddOrUpdatePipeline
{
    /// <summary>Returns whether the player gained or lost an achievement pass for this point.</summary>
    public async Task<bool> RecalculatePlayerScoresForMapAsync(
        RankedMapId mapId, Point.PointId pointId, PlayerId playerId, bool updateRanks = true,
        CancellationToken token = default)
        => (await RecalculatePlayersForMapAsync(mapId, pointId, [playerId], updateRanks, token)).Length != 0;

    /// <summary>Recalculates one page of players and returns those whose achievement pass changed.</summary>
    internal async Task<PlayerId[]> RecalculatePlayersForMapAsync(
        RankedMapId mapId, Point.PointId pointId, PlayerId[] playerIds, bool updateRanks, CancellationToken token)
        => (await RecalculatePlayersForMapsAsync(null, [mapId], pointId, playerIds, updateRanks, token))
            .PlayersWithChangedPasses
            .ToArray();

    internal async Task<MapScoreChanges> RecalculatePlayersForMapsAsync(
        ContextId? contextId, RankedMapId[] mapIds, Point.PointId pointId, PlayerId[] playerIds, bool updateRanks,
        CancellationToken token)
    {
        var batch = new MapScoreBatch(contextId, mapIds, pointId, playerIds, updateRanks);
        var changes = new MapScoreChanges();

        await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (dbContext, batch, changes),
            static async (state, token) =>
            {
                await using var transaction = await state.dbContext.Database.BeginTransactionAsync(token);

                try
                {
                    await RankedScoreUpdateRankPipeline.LockPlayersAsync(state.batch.PlayerIds, state.dbContext, token);
                    await RankedScoreUpdateRankPipeline.LockMapsAsync(state.batch.MapIds, state.dbContext, token);

                    // A retry after a lost commit response may see the previous attempt's new passes.
                    await RecalculateLockedMapScoresAsync(state.batch, state.changes, state.dbContext, token);
                    await transaction.CommitAsync(token);
                }
                finally
                {
                    state.dbContext.ChangeTracker.Clear();
                }
            }, token);

        return changes;
    }

    private static async Task RecalculateLockedMapScoresAsync(
        MapScoreBatch batch, MapScoreChanges changes, ServerDbContext dbContext, CancellationToken token)
    {
        var (contextId, mapIds, pointId, playerIds, updateRanks) = batch;
        var context = await dbContext.Contexts
            .Where(x => contextId == null
                ? x.RankedMaps.Any(m => ((IEnumerable<RankedMapId>)mapIds).Contains(m.Id))
                : x.Id == contextId)
            .Select(x => new
            {
                x.Id,
                x.GuildId,
                Points = x.Points
                    .Where(p => p.Id == pointId)
                    .Select(p => new PointForRanking(p.Id, p.CurveSettings, p.ModifierValues))
                    .ToArray(),
                Maps = x.RankedMaps
                    .Where(m => ((IEnumerable<RankedMapId>)mapIds).Contains(m.Id))
                    .Select(m => _mapForRanking.Invoke(m))
                    .ToArray()
            })
            .AsSingleQuery()
            .SingleOrDefaultAsync(token);

        if (context is null || context.Points is not [var point] || context.Maps.Length == 0) return;

        // A removal can commit after the caller reads the page but before we acquire the player locks.
        var members = await dbContext.ContextMembers
            .Where(x =>
                x.GuildId == context.GuildId
                && x.ContextId == context.Id
                && ((IEnumerable<PlayerId>)playerIds).Contains(x.PlayerId))
            .Select(x => x.PlayerId)
            .ToArrayAsync(token);

        if (members.Length == 0) return;

        var currentMapIds = context.Maps
            .Select(x => x.Id)
            .ToArray();
        var difficultyIds = context.Maps
            .SelectMany(x => x.Difficulties)
            .Select(x => x.Id)
            .Distinct()
            .ToArray();
        var scores = await GetScoresForRankingAsync(members, difficultyIds, [context.GuildId], dbContext, token);
        var existing = await dbContext.RankedScores
            .Where(x =>
                x.PointId == pointId
                && ((IEnumerable<RankedMapId>)currentMapIds).Contains(x.RankedMapId)
                && ((IEnumerable<PlayerId>)members).Contains(x.PlayerId))
            .ToArrayAsync(token);
        var curves = point.CurveSettings.AccuracyBonusRatio > 0
                     && point.CurveSettings.MapCurvePolicy != PointCurvePolicy.Shared
            ? await dbContext.RankedMapPointCurves
                .Where(x => x.PointId == pointId && ((IEnumerable<RankedMapId>)currentMapIds).Contains(x.RankedMapId))
                .Select(x => new { x.RankedMapId, x.Curve })
                .ToDictionaryAsync(x => (x.RankedMapId, pointId), x => new CurveForRanking(x.Curve, []), token)
            : [];

        // A pass can change on one map while the player retains a pass on another.
        var changed = existing
            .OfType<PointGivingRankedScore>()
            .Select(x => (x.PlayerId, x.RankedMapId))
            .ToHashSet();
        var points = new Dictionary<ContextId, PointForRanking[]> { [context.Id] = context.Points };
        var ranked = await RankAndSaveScoresAsync(
            new ScoreRankingContext(context.Maps, existing, points, scores, curves), dbContext, null, token);

        if (updateRanks)
            await RankedScoreUpdateRankPipeline.UpdateLockedMapRanksAsync(currentMapIds, dbContext, pointId, token);

        changed.SymmetricExceptWith(ranked
            .OfType<PointGivingRankedScore>()
            .Select(x => (x.PlayerId, x.RankedMapId)));
        changes.PlayersWithChangedPasses.UnionWith(changed.Select(x => x.PlayerId));

        // A better play can enter a curve even when the member already had a pass on the same map.
        if (point.CurveSettings.MapCurvePolicy == PointCurvePolicy.ScoreDerivedMapCurve)
        {
            var eligible = existing
                .OfType<PointGivingRankedScore>()
                .Select(x => x.Id)
                .ToHashSet();

            changes.EligibleScoresChanged |= !eligible.SetEquals(ranked
                .OfType<PointGivingRankedScore>()
                .Select(x => x.Id));
        }
    }

    internal sealed class MapScoreChanges
    {
        public HashSet<PlayerId> PlayersWithChangedPasses { get; } = [];
        public bool EligibleScoresChanged { get; set; }
    }

    private sealed record MapScoreBatch(
        ContextId? ContextId,
        RankedMapId[] MapIds,
        Point.PointId PointId,
        PlayerId[] PlayerIds,
        bool UpdateRanks);
}