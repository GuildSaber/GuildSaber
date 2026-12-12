using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.RankedScores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Guilds.Members.Pipelines;

public sealed class MemberRemovalPipeline(
    ServerDbContext dbContext,
    ScoreAddOrUpdatePipeline scores,
    IHeavyBackgroundTaskQueue queue,
    IServiceScopeFactory scopeFactory)
{
    internal readonly record struct AffectedMap(RankedMapId RankedMapId, Point.PointId PointId);

    /// <remarks>The caller owns the guild transaction. Raw scores and guild verdicts survive rejoining.</remarks>
    internal async Task<AffectedMap[]> RemoveRankingsAsync(
        GuildId guildId, PlayerId playerId, CancellationToken token)
    {
        await RankedScoreUpdateRankPipeline.LockPlayerAsync(playerId, dbContext, exclusive: true, token);
        var rankedScores = dbContext.RankedScores.Where(x => x.GuildId == guildId && x.PlayerId == playerId);
        var mapIds = await rankedScores.Select(x => x.RankedMapId).Distinct().ToArrayAsync(token);
        await RankedScoreUpdateRankPipeline.LockMapsAsync(mapIds, dbContext, token);

        // A valid score can be an accuracy benchmark even when another score was selected for points.
        var affected = await rankedScores.OfType<PointGivingRankedScore>()
            .Where(x => dbContext.Points.Any(point =>
                point.Id == x.PointId
                && point.CurveSettings.MapCurvePolicy == PointCurvePolicy.ScoreDerivedMapCurve
                && point.CurveSettings.AccuracyBonusRatio > 0))
            .Select(x => new AffectedMap(x.RankedMapId, x.PointId))
            .Distinct()
            .ToArrayAsync(token);

        await rankedScores.ExecuteDeleteAsync(token);
        await dbContext.ContextMembers.Where(x => x.GuildId == guildId && x.PlayerId == playerId)
            .ExecuteDeleteAsync(token);
        await RankedScoreUpdateRankPipeline.UpdateLockedMapRanksAsync(mapIds, dbContext, null, token);
        return affected;
    }

    internal async ValueTask RefreshAfterRemovalAsync(PlayerId playerId, AffectedMap[] affected)
    {
        await scores.ClearPlayerCacheAsync(playerId);
        if (affected.Length == 0) return;

        // A single player can affect more maps than the bounded queue can hold.
        await queue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var curves = scope.ServiceProvider.GetRequiredService<PointCurveService>();
            var pipeline = scope.ServiceProvider.GetRequiredService<MapPointCurvePipeline>();
            foreach (var map in affected)
                if (await curves.RefreshAsync(map.RankedMapId, map.PointId, token))
                    await pipeline.ExecuteAsync(map.RankedMapId, map.PointId, regenerate: false, token: token);
        });
    }
}