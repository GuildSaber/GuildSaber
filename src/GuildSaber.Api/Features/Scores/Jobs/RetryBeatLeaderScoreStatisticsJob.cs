using System.Data;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Mappers.BeatLeader;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.Scores;
using Microsoft.EntityFrameworkCore;
using StatisticsRetry = GuildSaber.Database.Models.Server.Scores.BeatLeaderScore.EStatisticsRetry;

namespace GuildSaber.Api.Features.Scores.Jobs;

public sealed class RetryBeatLeaderScoreStatisticsJob(
    ServerDbContext dbContext,
    BeatLeaderApi beatLeaderApi,
    ScoreAddOrUpdatePipeline scores,
    PointCurveService curves,
    MapPointCurvePipeline mapCurves,
    MemberStatsPipeline members,
    ILogger<RetryBeatLeaderScoreStatisticsJob> logger)
{
    private const int BatchSize = 128;

    private readonly record struct Target(ScoreId Id, BeatLeaderScoreId BeatLeaderScoreId, StatisticsRetry Step);

    public async Task DoWorkAsync(CancellationToken token)
    {
        var cursor = default(ScoreId);
        while (true)
        {
            var after = cursor;
            var pending = await dbContext.BeatLeaderScores
                .Where(x => x.StatisticsRetry.HasValue && x.Id > after && x.BeatLeaderScoreId.HasValue)
                .OrderBy(x => x.Id)
                .Select(x => new Target(x.Id, x.BeatLeaderScoreId!.Value, x.StatisticsRetry!.Value))
                .Take(BatchSize)
                .ToArrayAsync(token);

            if (pending.Length == 0) return;
            cursor = pending[^1].Id;

            var ready = new List<Target>(pending.Length);
            foreach (var target in pending)
                try
                {
                    if (target.Step == StatisticsRetry.Download)
                    {
                        if (await FetchStatisticsAsync(target, token))
                            ready.Add(target with { Step = StatisticsRetry.Recalculate });
                    }
                    // A resumed repair may have already saved a benchmark. Promote it before touching any rankings
                    // so a worker finishing the original calculation cannot acknowledge the map rebuild.
                    else if (target.Step == StatisticsRetry.RebuildMapRankings
                             || await PendingScore(target).ExecuteUpdateAsync(
                                 setters => setters.SetProperty(x => x.StatisticsRetry,
                                     StatisticsRetry.RebuildMapRankings),
                                 token) > 0)
                    {
                        ready.Add(target with { Step = StatisticsRetry.RebuildMapRankings });
                    }
                }
                catch (Exception exception) when (!token.IsCancellationRequested)
                {
                    dbContext.ChangeTracker.Clear();
                    logger.LogError(exception,
                        "Failed to recover statistics for score {ScoreId} (BeatLeader {BeatLeaderScoreId})",
                        target.Id, target.BeatLeaderScoreId);
                }

            if (ready.Count == 0) continue;

            try
            {
                await RecalculateAsync(ready, token);

                foreach (var target in ready)
                    await PendingScore(target).ExecuteUpdateAsync(
                        setters => setters.SetProperty(x => x.StatisticsRetry, (StatisticsRetry?)null), token);
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                dbContext.ChangeTracker.Clear();
                logger.LogError(exception, "Failed to finish recalculating BeatLeader statistics for scores {ScoreIds}",
                    string.Join(", ", ready.Select(x => x.Id)));
            }
        }
    }

    private IQueryable<BeatLeaderScore> PendingScore(Target target) => dbContext.BeatLeaderScores
        .Where(x => x.Id == target.Id && x.BeatLeaderScoreId == target.BeatLeaderScoreId
                                      && x.StatisticsRetry == target.Step);

    private async Task<bool> FetchStatisticsAsync(Target target, CancellationToken token)
    {
        if (!(await beatLeaderApi.GetScoreStatisticsAsync(target.BeatLeaderScoreId, token))
            .TryGetValue(out var statistics, out var error))
        {
            logger.LogWarning("Statistics retry failed for score {ScoreId} (BeatLeader {BeatLeaderScoreId}): {Error}",
                target.Id, target.BeatLeaderScoreId, error);
            return false;
        }

        var pending = PendingScore(target);
        if (statistics.Map() is not { } recovered)
        {
            await pending.ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.StatisticsRetry, (StatisticsRetry?)null), token);
            return false;
        }

        return await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (dbContext, pending, recovered), static async (state, token) =>
            {
                await using var transaction =
                    await state.dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
                state.dbContext.ChangeTracker.Clear();
                if (await state.pending.AsTracking().SingleOrDefaultAsync(token) is not { } score) return false;

                state.dbContext.Entry(score).ComplexProperty(x => x.Statistics).CurrentValue = state.recovered;
                score.StatisticsRetry = StatisticsRetry.Recalculate;
                await state.dbContext.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                return true;
            }, token);
    }

    private async Task RecalculateAsync(List<Target> ready, CancellationToken token)
    {
        var ids = ready.Select(x => x.Id).ToArray();
        var matches = await (
                from score in dbContext.BeatLeaderScores
                join version in dbContext.MapVersions on score.SongDifficultyId equals version.SongDifficultyId
                join map in dbContext.RankedMaps on version.RankedMapId equals map.Id
                where ((IEnumerable<ScoreId>)ids).Contains(score.Id)
                      && (score.StatisticsRetry == StatisticsRetry.Recalculate
                          || score.StatisticsRetry == StatisticsRetry.RebuildMapRankings)
                      && map.Context.ContextMembers.Any(member => member.PlayerId == score.PlayerId)
                select new { score.StatisticsRetry, score.PlayerId, map.ContextId, version.RankedMapId })
            .Distinct()
            .ToArrayAsync(token);

        foreach (var group in matches.GroupBy(x => x.ContextId))
        {
            var context = await dbContext.Contexts
                .Include(x => x.Points)
                .SingleAsync(x => x.Id == group.Key, token);
            var rebuiltMaps = new HashSet<RankedMapId>();
            foreach (var map in group.GroupBy(x => x.RankedMapId))
            {
                var players = map.Select(x => x.PlayerId).Distinct().ToArray();
                foreach (var point in context.Points)
                {
                    foreach (var player in players)
                        await scores.RecalculatePlayerScoresForMapAsync(map.Key, point.Id, player, updateRanks: false,
                            token);

                    // A previous attempt may have saved the new curve before it finished reranking other players.
                    if (point.CurveSettings is
                            { MapCurvePolicy: PointCurvePolicy.ScoreDerivedMapCurve, AccuracyBonusRatio: > 0 }
                        && (await curves.RefreshAsync(map.Key, point.Id, token)
                            || map.Any(x => x.StatisticsRetry == StatisticsRetry.RebuildMapRankings)))
                    {
                        await mapCurves.ExecuteAsync(map.Key, point.Id, regenerate: false, refreshMemberStats: false,
                            token: token);
                        rebuiltMaps.Add(map.Key);
                    }
                    else
                    {
                        await RankedScoreUpdateRankPipeline.UpdateRanksForRankedMapsAsync([map.Key], dbContext,
                            point.Id, token);
                    }
                }
            }

            var playerIds = group.Select(x => x.PlayerId).Distinct().ToArray();
            var candidates = dbContext.ContextMembers
                .Where(member =>
                    member.ContextId == context.Id
                    && (((IEnumerable<PlayerId>)playerIds).Contains(member.PlayerId)
                        || dbContext.RankedScores.Any(score =>
                            rebuiltMaps.Contains(score.RankedMapId) && score.PlayerId == member.PlayerId)))
                .Select(member => member.PlayerId);
            await members.ExecuteAsync(context, candidates, token: token);
        }
    }
}