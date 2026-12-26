using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Points;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.PointCurves;

/// <summary>Reuses normal scoring transforms for one context and point, in bounded player pages.</summary>
public sealed class MapPointCurvePipeline(
    ServerDbContext db,
    ScoreAddOrUpdatePipeline scoreAddOrUpdatePipeline,
    PointCurveService curves,
    MemberStatsPipeline memberStatsPipeline,
    MemberAchievementStatsPipeline achievements)
{
    private const int PlayerBatchSize = 128;

    public Task ExecuteAsync(
        RankedMapId mapId, Point.PointId pointId, bool regenerate,
        PlayerId? affectedPlayer = null, bool refreshMemberStats = true, CancellationToken token = default)
        => ExecuteCoreAsync(null, [mapId], pointId, regenerate, affectedPlayer,
            refreshMemberStats ? EMemberRefresh.Incremental : EMemberRefresh.None, token);

    /// <summary>Applies an already published batch of curves for one context and point.</summary>
    internal Task ExecuteBatchAsync(
        ContextId contextId, RankedMapId[] mapIds, Point.PointId pointId, CancellationToken token)
        => ExecuteCoreAsync(contextId, mapIds, pointId, false, null, EMemberRefresh.Incremental, token);

    internal Task RetryAsync(RankedMapId mapId, Point.PointId pointId, CancellationToken token)
    {
        // The first attempt may have committed passes before saving progress. A retry sees no pass change.
        return ExecuteCoreAsync(null, [mapId], pointId, true, null, EMemberRefresh.Full, token);
    }

    private async Task ExecuteCoreAsync(
        ContextId? contextId, RankedMapId[] requestedMaps, Point.PointId pointId, bool regenerate,
        PlayerId? affectedPlayer, EMemberRefresh refresh, CancellationToken token)
    {
        var project = MemberStatsContext.Project(pointId);
        var scope = await db.Contexts
            .Where(x => contextId == null
                ? x.RankedMaps.Any(m => ((IEnumerable<RankedMapId>)requestedMaps).Contains(m.Id))
                : x.Id == contextId)
            .Select(x => new
            {
                Context = project.Invoke(x),
                MapIds = x.RankedMaps
                    .Where(m => ((IEnumerable<RankedMapId>)requestedMaps).Contains(m.Id))
                    .Select(m => m.Id)
                    .ToArray()
            })
            .AsSingleQuery()
            .SingleOrDefaultAsync(token);

        if (scope is null || scope.Context.Points.Count == 0 || scope.MapIds.Length == 0)
            return;

        var context = scope.Context;
        var mapIds = scope.MapIds;
        var members = db.ContextMembers.Where(x => x.GuildId == context.GuildId && x.ContextId == context.Id);

        try
        {
            // A scoring pass can discover plays saved after the last benchmark read, including ties.
            // Repeat only when the curve changed and applying it found another change in eligibility.
            var eligibleScoresChanged = await ScorePlayersAsync();
            var refreshCurve = regenerate || (contextId.HasValue && eligibleScoresChanged);

            while (refreshCurve && (await curves.RefreshBatchAsync(mapIds, pointId, token)).Count > 0)
                refreshCurve = await ScorePlayersAsync();
        }
        catch (Exception error) when (refresh == EMemberRefresh.Full
                                      && error is not OperationCanceledException
                                      && !token.IsCancellationRequested)
        {
            // The final retry may have committed passes before the curve failed again.
            // Keep their ranks, points and XP consistent with the last published curve.
            await RefreshStatsAsync();
            throw;
        }

        await RefreshStatsAsync();
        return;

        async Task RefreshStatsAsync()
        {
            await RankedScoreUpdateRankPipeline.UpdateRanksForRankedMapsAsync(mapIds, db, pointId, token);

            if (refresh == EMemberRefresh.Incremental
                && affectedPlayer is { } playerId
                && await members.AnyAsync(x => x.PlayerId == playerId, token))
            {
                // Cascading deletion may have removed the previous selected pass before recalculation could compare it.
                await achievements.ExecuteAsync(playerId, context.GuildId, context.Id, token);
                db.ChangeTracker.Clear();
            }

            if (refresh != EMemberRefresh.None)
                await memberStatsPipeline.ExecuteAsync(context, Players(),
                    refreshAchievements: refresh == EMemberRefresh.Full, token: token);
        }

        IQueryable<PlayerId> Players()
        {
            // Joining members after the union can rescan both score sources once per member.
            var played = db.Scores
                .Where(x => members.Any(m => m.PlayerId == x.PlayerId)
                            && db.MapVersions.Any(v =>
                                ((IEnumerable<RankedMapId>)mapIds).Contains(v.RankedMapId)
                                && v.SongDifficultyId == x.SongDifficultyId))
                .Select(x => x.PlayerId);
            var ranked = db.RankedScores
                .Where(x => x.PointId == pointId
                            && ((IEnumerable<RankedMapId>)mapIds).Contains(x.RankedMapId)
                            && members.Any(m => m.PlayerId == x.PlayerId))
                .Select(x => x.PlayerId);

            return played
                .Concat(ranked)
                .Concat(members.Where(x => x.PlayerId == affectedPlayer).Select(x => x.PlayerId))
                .Distinct();
        }

        async Task<bool> ScorePlayersAsync()
        {
            var after = 0;
            var changedEligibility = false;

            while (true)
            {
                var boundary = new PlayerId(after);

                var players = await Players()
                    .Where(x => x > boundary)
                    .OrderBy(x => x)
                    .Take(PlayerBatchSize)
                    .ToArrayAsync(token);

                if (players.Length == 0)
                    break;

                var changes = await scoreAddOrUpdatePipeline.RecalculatePlayersForMapsAsync(
                    context.Id, mapIds, pointId, players, updateRanks: false, token);

                changedEligibility |= changes.EligibleScoresChanged;

                if (refresh == EMemberRefresh.Incremental && changes.PlayersWithChangedPasses.Count != 0)
                {
                    // A deletion needs a refresh even if the pass was already gone. Handle it after rescoring.
                    var changed = changes.PlayersWithChangedPasses
                        .Where(x => x != affectedPlayer)
                        .ToArray();

                    if (changed.Length != 0)
                    {
                        await achievements.ExecuteBatchAsync(changed, context.GuildId, context.Id, token);
                        db.ChangeTracker.Clear();
                    }
                }

                if (players.Length < PlayerBatchSize)
                    break;

                after = players[^1].Value;
            }

            return changedEligibility;
        }
    }

    private enum EMemberRefresh
    {
        None,
        Incremental,
        Full
    }
}