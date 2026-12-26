using System.Diagnostics;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Calculations;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using EInvalidReason = GuildSaber.Database.Models.Server.RankedScores.InvalidRankedScore.EInvalidReason;

namespace GuildSaber.Api.Features.Scores.Pipelines;

public sealed partial class ScoreAddOrUpdatePipeline(
    ServerDbContext dbContext,
    IServiceScopeFactory scopeFactory,
    HybridCache cache,
    PointCurveService pointCurves)
{
    internal const string PlayerContextsCacheTag = "ScoringPlayerContexts";

    private static readonly HybridCacheEntryOptions _cacheEntryOptions = new()
    {
        Expiration = TimeSpan.FromMinutes(5)
    };

    private static readonly string[] _cacheTags = [PlayerContextsCacheTag];

    private static readonly Func<ServerDbContext, PlayerId, IAsyncEnumerable<Context>>
        _getContextWithPointsForPlayerQuery = EF.CompileAsyncQuery((ServerDbContext dbContext, PlayerId playerId)
            => dbContext.ContextMembers
                .Where(x => x.PlayerId == playerId)
                .Include(x => x.Context).ThenInclude(x => x.Points)
                .Select(x => x.Context));

    private record ScoreRankingContext(
        RankedMap[] RankedMapsWithVersionsWithSongDifficulty,
        RankedScore[] ExistingRankedScores,
        Context[] ContextsWithPoints,
        AbstractScore[] Scores,
        IReadOnlyDictionary<(RankedMapId, Point.PointId), RankedMapPointCurve> Curves,
        IReadOnlyDictionary<ScoreId, StoredScore>? PreviousScores = null
    );

    /// <summary>
    /// Represents a processing context for a single score within the ranking system calculation.
    /// </summary>
    /// <remarks>
    /// This context encapsulates all components needed to evaluate a single score:
    /// <list type="bullet">
    ///     <item>The ranked map that contains the evaluated song difficulty</item>
    ///     <item>The specific song difficulty (tied to a map version being processed)</item>
    ///     <item>The point configuration from a guild context that defines scoring rules</item>
    ///     <item>The player's actual score for this song difficulty</item>
    /// </list>
    /// Used when iterating through all combinations of map versions and points to calculate
    /// individual ranked scores before selecting the best ones.
    /// </remarks>
    private record RankedScoreTransformContext(
        RankedMap Map,
        SongDifficulty SongDifficulty,
        Point Point,
        AbstractScore Score,
        CustomCurve? AccuracyCurve,
        ScoreVerdictDecision? Verdict
    );

    public readonly record struct PipelineResult(Context[] ImpactedContextsWithPoints);

    public ValueTask ClearPlayerCacheAsync(PlayerId playerId, CancellationToken token = default)
        => cache.RemoveAsync(PlayerContextsCacheKey(playerId, pointCurves.SettingsVersion), token);

    /// <remarks>
    /// There is codebase assumption that all scores going in are stored and updated by default, don't change this behavior.
    /// </remarks>
    public async Task<PipelineResult> ExecuteAsync(
        AbstractScore scoreToAdd, bool refreshCurveBenchmarks = false, CancellationToken token = default)
    {
        var previous = new Dictionary<ScoreId, StoredScore>();
        SongDifficultyId[] difficulties = [scoreToAdd.SongDifficultyId];

        await SaveScoresAsync([scoreToAdd], difficulties, dbContext, previous, token);

        return await RankScoresAsync(scoreToAdd.PlayerId, difficulties, previous, null,
            refreshCurveBenchmarks, token);
    }

    public Task<PipelineResult> RecalculateAsync(AbstractScore score, GuildId? guildId, CancellationToken token)
        => RankScoresAsync(score.PlayerId, [score.SongDifficultyId], null, guildId, refreshCurveBenchmarks: true, token);

    internal Task<PipelineResult> RecalculateAsync(
        PlayerId playerId, SongDifficultyId[] difficultyIds, CancellationToken token)
        => RankScoresAsync(playerId, difficultyIds, null, null, refreshCurveBenchmarks: true, token);

    private async Task<PipelineResult> RankScoresAsync(
        PlayerId playerId, SongDifficultyId[] difficultyIds, IReadOnlyDictionary<ScoreId, StoredScore>? previous,
        GuildId? guildId, bool refreshCurveBenchmarks, CancellationToken token)
    {
        var (rankingContext, rankedScores) = await dbContext.Database
            .CreateExecutionStrategy()
            .ExecuteAsync((pipeline: this, playerId, difficultyIds, previous, guildId), static (state, token) =>
                state.pipeline.RecalculateRankedScoresAsync(state.playerId, state.difficultyIds, state.previous,
                    state.guildId, token), token);

        await MaybeQueueCurveRefreshesAsync(rankingContext, rankedScores, refreshCurveBenchmarks, pointCurves, token);

        return new PipelineResult(guildId is null
            ? rankingContext.ContextsWithPoints
            : rankingContext.ContextsWithPoints
                .Where(context => rankingContext.RankedMapsWithVersionsWithSongDifficulty
                    .Any(map => map.ContextId == context.Id))
                .ToArray());
    }

    private async Task<(ScoreRankingContext rankingContext, RankedScore[] rankedScores)>
        RecalculateRankedScoresAsync(
            PlayerId playerId, SongDifficultyId[] difficultyIds, IReadOnlyDictionary<ScoreId, StoredScore>? previous,
            GuildId? guildId, CancellationToken token)
    {
        var settingsVersion = pointCurves.SettingsVersion;
        var contextsWithPoints = await GetContextWithPointsForPlayerAsync(
            playerId, settingsVersion, cache, scopeFactory, token);

        // Another worker may have cached the player's contexts before they joined a guild.
        var targets = dbContext.RankedMaps.Where(x =>
            (guildId == null || x.GuildId == guildId)
            && dbContext.ContextMembers.Any(m => m.ContextId == x.ContextId && m.PlayerId == playerId)
            && x.MapVersions.Any(v => ((IEnumerable<SongDifficultyId>)difficultyIds).Contains(v.SongDifficultyId)));
        var rankedMapIds = await targets.Select(x => x.Id).ToArrayAsync(token);

        if (rankedMapIds.Length == 0)
        {
            dbContext.ChangeTracker.Clear();

            return (new ScoreRankingContext([], [], contextsWithPoints, [],
                new Dictionary<(RankedMapId, Point.PointId), RankedMapPointCurve>()), []);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(token);

        try
        {
            await RankedScoreUpdateRankPipeline.LockPlayerAsync(playerId, dbContext, exclusive: false,
                token);
            await RankedScoreUpdateRankPipeline.LockMapsAsync(rankedMapIds, dbContext, token);

            // A revision or removal can invalidate the initial targets while the scorer waits for locks.
            var rankedMaps = await targets
                .Where(x => ((IEnumerable<RankedMapId>)rankedMapIds).Contains(x.Id))
                .Include(x => x.MapVersions)
                .ThenInclude(x => x.SongDifficulty)
                .ToArrayAsync(token);

            // A settings update may have invalidated the snapshot while we waited for the locks.
            var currentSettingsVersion = pointCurves.SettingsVersion;
            if (settingsVersion != currentSettingsVersion)
                contextsWithPoints = await GetContextWithPointsForPlayerAsync(
                    playerId, currentSettingsVersion, cache, scopeFactory, token);

            if (rankedMaps.Any(map => !contextsWithPoints.Any(context => context.Id == map.ContextId)))
            {
                contextsWithPoints = await _getContextWithPointsForPlayerQuery(dbContext, playerId)
                    .ToArrayAsync(token);
                await cache.SetAsync(PlayerContextsCacheKey(playerId, currentSettingsVersion),
                    contextsWithPoints, _cacheEntryOptions, _cacheTags, token);
            }

            if (guildId.HasValue)
                contextsWithPoints = contextsWithPoints.Where(x => x.GuildId == guildId).ToArray();

            var rankingContext = await PrepareScoreRankingContextAsync(
                playerId, rankedMaps, contextsWithPoints, dbContext, previous, token);

            var rankedScores = await RankAndSaveScoresAsync(rankingContext, dbContext, token);
            await RankedScoreUpdateRankPipeline.UpdateLockedMapRanksAsync(
                rankingContext.RankedMapsWithVersionsWithSongDifficulty.Select(x => x.Id), dbContext, null, token);

            await transaction.CommitAsync(token);

            return (rankingContext, rankedScores);
        }
        finally
        {
            // A retried transaction must start without entities from its rolled-back attempt.
            dbContext.ChangeTracker.Clear();
        }
    }

    private static async ValueTask MaybeQueueCurveRefreshesAsync(
        ScoreRankingContext rankingContext, RankedScore[] rankedScores, bool refreshCurveBenchmarks,
        PointCurveService pointCurves, CancellationToken token)
    {
        if (rankedScores.Length == 0)
            return;

        // Queue after commit because heavy imports can execute this work inline in another scope.
        foreach (var group in rankedScores.GroupBy(x => (x.RankedMapId, x.PointId)))
            if (ShouldRefreshCurve(rankingContext, group.Key, group, refreshCurveBenchmarks))
                await pointCurves.QueueRefreshAsync(group.Key.RankedMapId, group.Key.PointId, token);
    }

    /// <summary>Recalculates a player's ranked scores for one map and point type.</summary>
    /// <returns>Whether the player's selected pass eligibility changed.</returns>
    public Task<bool> RecalculatePlayerScoresForMapAsync(
        RankedMapId mapId, Point.PointId pointId, PlayerId playerId, bool updateRanks = true,
        CancellationToken token = default)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (dbContext, mapId, pointId, playerId, updateRanks),
            static async (state, token) =>
            {
                await using var transaction = await state.dbContext.Database.BeginTransactionAsync(token);

                try
                {
                    await RankedScoreUpdateRankPipeline.LockPlayerAsync(state.playerId, state.dbContext,
                        exclusive: false, token);
                    await RankedScoreUpdateRankPipeline.LockMapsAsync([state.mapId], state.dbContext, token);

                    var passChanged = await RecalculateLockedMapScoresAsync(
                        state.mapId, state.pointId, state.playerId, state.updateRanks,
                        state.dbContext, token);

                    await transaction.CommitAsync(token);

                    return passChanged;
                }
                finally
                {
                    state.dbContext.ChangeTracker.Clear();
                }
            }, token);

    /// <remarks>The caller owns the transaction and exclusive access to this map.</remarks>
    private static async Task<bool> RecalculateLockedMapScoresAsync(
        RankedMapId mapId, Point.PointId pointId, PlayerId playerId, bool updateRanks,
        ServerDbContext dbContext, CancellationToken token)
    {
        var map = await dbContext.RankedMaps
            .Include(x => x.MapVersions)
            .ThenInclude(x => x.SongDifficulty)
            .SingleOrDefaultAsync(x => x.Id == mapId, token);

        if (map is null) return false;

        if (!await dbContext.ContextMembers
                .AnyAsync(x => x.ContextId == map.ContextId && x.PlayerId == playerId, token))
            return false;

        var context = await dbContext.Contexts
            .Include(x => x.Points.Where(p => p.Id == pointId))
            .SingleAsync(x => x.Id == map.ContextId, token);

        var point = context.Points.SingleOrDefault(x => x.Id == pointId);

        if (point is null) return false;

        context.Points = [point];

        var difficultyIds = map.MapVersions
            .Select(x => x.SongDifficultyId)
            .ToArray();

        var scores = await GetScoresForRankingAsync([playerId], difficultyIds, [map.GuildId], dbContext, token);

        var existing = await dbContext.RankedScores
            .Where(x =>
                x.RankedMapId == mapId
                && x.PointId == pointId
                && x.PlayerId == playerId)
            .ToArrayAsync(token);

        var hadAchievementPass = existing.Any(x => x is PointGivingRankedScore);

        var curves = new Dictionary<(RankedMapId, Point.PointId), RankedMapPointCurve>();

        if (point.CurveSettings.AccuracyBonusRatio > 0 && point.CurveSettings.MapCurvePolicy != PointCurvePolicy.Shared)
        {
            var curve = await dbContext.RankedMapPointCurves
                .Where(x => x.RankedMapId == mapId && x.PointId == pointId)
                .SingleOrDefaultAsync(token);

            if (curve is not null) curves.Add((mapId, pointId), curve);
        }

        var rankedScores = await RankAndSaveScoresAsync(
            new ScoreRankingContext([map], existing, [context], scores, curves), dbContext, token);

        if (updateRanks)
            await RankedScoreUpdateRankPipeline.UpdateLockedMapRanksAsync([mapId], dbContext, pointId, token);

        return hadAchievementPass != rankedScores.Any(x => x is PointGivingRankedScore);
    }

    private static async Task<RankedScore[]> RankAndSaveScoresAsync(
        ScoreRankingContext context, ServerDbContext dbContext, CancellationToken token)
    {
        var rankedScores = SetStateForBestRankedScorePerGroup(RecalculateRankedScores(context))
            .ToArray();

        var existing = context.ExistingRankedScores.ToDictionary(x => x.Id);

        // A replay still evaluates every candidate, but only changed rows need a write.
        foreach (var rankedScore in rankedScores)
        {
            // Raw scores are saved separately. Keep them out of the tracked graph.
            rankedScore.Score = null!;
            if (existing.TryGetValue(rankedScore.Id, out var current)
                && current.GetType() == rankedScore.GetType()
                && current.IsSelected == rankedScore.IsSelected
                && current.EffectiveScore == rankedScore.EffectiveScore
                && (current as ScoredRankedScore)?.RawPoints == (rankedScore as ScoredRankedScore)?.RawPoints
                && (current as InvalidRankedScore)?.InvalidReason == (rankedScore as InvalidRankedScore)?.InvalidReason)
                continue;

            dbContext.RankedScores.Update(rankedScore);
        }

        await dbContext.SaveChangesAsync(token);
        return rankedScores;
    }

    private static async Task<ScoreRankingContext> PrepareScoreRankingContextAsync(
        PlayerId playerId, RankedMap[] rankedMaps, Context[] contextsWithPointsForPlayer,
        ServerDbContext dbContext, IReadOnlyDictionary<ScoreId, StoredScore>? previous, CancellationToken token)
    {
        if (rankedMaps.Length == 0)
            return new ScoreRankingContext(rankedMaps, [], contextsWithPointsForPlayer, [],
                new Dictionary<(RankedMapId, Point.PointId), RankedMapPointCurve>(), previous);

        var rankedMapsIds = rankedMaps
            .Select(x => x.Id)
            .ToArray();

        var rankedScores = await dbContext.RankedScores
            .Where(x =>
                x.PlayerId == playerId
                && ((IEnumerable<RankedMapId>)rankedMapsIds).Contains(x.RankedMapId))
            .ToArrayAsync(token);

        var songDifficultyIds = rankedMaps
            .SelectMany(x => x.MapVersions)
            .Select(x => x.SongDifficultyId)
            .ToArray();

        // Every version can contribute the selected score for a ranked map.
        var scores = await GetScoresForRankingAsync([playerId], songDifficultyIds,
            rankedMaps.Select(x => x.GuildId).Distinct().ToArray(), dbContext, token);

        var pointIds = contextsWithPointsForPlayer
            .SelectMany(x => x.Points)
            .Where(x =>
                x.CurveSettings.AccuracyBonusRatio > 0
                && x.CurveSettings.MapCurvePolicy != PointCurvePolicy.Shared)
            .Select(x => x.Id)
            .ToArray();

        var curves = pointIds.Length == 0
            ? []
            : await dbContext.RankedMapPointCurves
                .Where(x =>
                    ((IEnumerable<RankedMapId>)rankedMapsIds).Contains(x.RankedMapId)
                    && ((IEnumerable<Point.PointId>)pointIds).Contains(x.PointId))
                .ToDictionaryAsync(x => (x.RankedMapId, x.PointId), token);

        return new ScoreRankingContext(rankedMaps, rankedScores, contextsWithPointsForPlayer, scores,
            curves, previous);
    }

    private static Task<AbstractScore[]> GetScoresForRankingAsync(
        IEnumerable<PlayerId> playerIds, IEnumerable<SongDifficultyId> difficultyIds, IEnumerable<GuildId> guildIds,
        ServerDbContext dbContext, CancellationToken token)
        => dbContext.Scores
            .Where(x => playerIds.Contains(x.PlayerId) && difficultyIds.Contains(x.SongDifficultyId))
            .Include(x => x.Verdicts.Where(verdict => guildIds.Contains(verdict.GuildId)))
            .AsSingleQuery()
            .ToArrayAsync(token);

    private static bool ShouldRefreshCurve(
        ScoreRankingContext context,
        (RankedMapId MapId, Point.PointId PointId) key,
        IEnumerable<RankedScore> candidates,
        bool refreshCurveBenchmarks)
    {
        var (mapId, pointId) = key;
        var point = context.ContextsWithPoints
            .SelectMany(x => x.Points)
            .First(x => x.Id == pointId);

        if (point.CurveSettings is not
            { AccuracyBonusRatio: > 0, MapCurvePolicy: PointCurvePolicy.ScoreDerivedMapCurve })
            return false;

        var map = context.RankedMapsWithVersionsWithSongDifficulty
            .Single(x => x.Id == mapId);

        var curve = context.Curves.GetValueOrDefault(key);
        var benchmarks = curve?.BenchmarkAccuracies ?? [];
        var current = BestAccuracy(context, candidates, map, pointId, beforeUpdate: false);

        // A missing override still needs bootstrapping when an existing score is replayed.
        if (curve is null) return current is not null;

        var previous = BestAccuracy(context, context.ExistingRankedScores, map, pointId,
            beforeUpdate: true, refreshCurveBenchmarks ? benchmarks : null);

        // Explicit replay also covers approvals and membership changes persisted before this call.
        if (!refreshCurveBenchmarks && Nullable.Equals(previous, current)) return false;

        // Only an entrant or a disappearing benchmark can affect a full benchmark set.
        return benchmarks.Length < point.CurveSettings.RunnerUpRewardFractions.Length + 1
               || previous >= benchmarks[^1]
               || current > benchmarks[^1];
    }

    private static double? BestAccuracy(
        ScoreRankingContext context, IEnumerable<RankedScore> entries, RankedMap map, Point.PointId pointId,
        bool beforeUpdate, double[]? formerBenchmarks = null)
    {
        double? best = null;
        SongDifficulty? difficulty = null;

        foreach (var entry in entries)
        {
            if (entry.RankedMapId != map.Id
                || entry.PointId != pointId
                || (formerBenchmarks is null && entry is not PointGivingRankedScore))
                continue;

            if (FindScore(context, entry.ScoreId, beforeUpdate) is not { } score || score.BaseScore <= 0
                || (formerBenchmarks is null && score.IsWin == false))
                continue;

            if (difficulty?.Id != entry.SongDifficultyId)
                difficulty = FindDifficulty(map, entry.SongDifficultyId);

            if (difficulty is null
                || !Accuracy.From(score.BaseScore, difficulty.Stats.MaxScore)
                    .TryGetValue(out var scoreAccuracy))
                continue;

            var accuracy = scoreAccuracy / 100d;

            // An already-ineligible entry matters on replay only if it could be a stored benchmark.
            if (formerBenchmarks is not null
                && (entry is not PointGivingRankedScore || score.IsWin == false)
                && !formerBenchmarks.Contains(accuracy))
                continue;

            if (best is null || accuracy > best) best = accuracy;
        }

        return best;
    }

    private static (BaseScore BaseScore, bool? IsWin)? FindScore(
        ScoreRankingContext context, ScoreId scoreId, bool beforeUpdate)
    {
        if (beforeUpdate && context.PreviousScores is { } previous && previous.TryGetValue(scoreId, out var original))
            return (original.BaseScore, original.IsWin);

        return FindScore(context.Scores, scoreId) is { } score
            ? (score.BaseScore, score.Statistics?.WinTracker.IsWin)
            : null;
    }

    private static AbstractScore? FindScore(ReadOnlySpan<AbstractScore> scores, ScoreId scoreId)
    {
        foreach (var score in scores)
            if (score.Id == scoreId)
                return score;

        return null;
    }

    private static SongDifficulty? FindDifficulty(RankedMap map, SongDifficultyId difficultyId)
        => map.MapVersions.FirstOrDefault(x => x.SongDifficultyId == difficultyId)?.SongDifficulty;

    private static IEnumerable<RankedScore> RecalculateRankedScores(
        ScoreRankingContext rankingContext)
    {
        var byDifficulty = rankingContext.Scores.ToLookup(x => x.SongDifficultyId);
        var existing = rankingContext.ExistingRankedScores.ToLookup(x => (x.ScoreId, x.RankedMapId, x.PointId));

        foreach (var rankedMap in rankingContext.RankedMapsWithVersionsWithSongDifficulty)
            // Ranked-score matching doesn't include play modes, so we process each difficulty once per ranked map.
        foreach (var mapVersion in rankedMap.MapVersions.DistinctBy(x => x.SongDifficultyId))
        foreach (var point in rankingContext.ContextsWithPoints.First(x => x.Id == rankedMap.ContextId).Points)
        foreach (var score in byDifficulty[mapVersion.SongDifficultyId])
        {
            var transformContext = new RankedScoreTransformContext(
                rankedMap,
                mapVersion.SongDifficulty,
                point,
                score,
                rankingContext.Curves.GetValueOrDefault((rankedMap.Id, point.Id))?.Curve,
                score.Verdicts.Find(x => x.GuildId == rankedMap.GuildId)?.Decision
            );

            var rankedScores = existing[(score.Id, rankedMap.Id, point.Id)];
            var anyRankedScores = false;
            foreach (var rankedScore in rankedScores)
            {
                anyRankedScores = true;
                yield return RecalculateRankedScore(transformContext, rankedScore);
            }

            if (!anyRankedScores)
                yield return RecalculateRankedScore(transformContext, null);
        }
    }

    private static RankedScore RecalculateRankedScore(RankedScoreTransformContext context, RankedScore? rankedScore)
    {
        var effectiveScore = ScoringUtils.CalculateScoreFromModifiers(
            context.Score.BaseScore,
            context.Score.Modifiers,
            context.Point.ModifierValues
        );

        var type = ScoringUtils.RecalculateRankedScoreType(
            context.Verdict,
            context.Score,
            context.Map.Requirements,
            context.SongDifficulty.Stats,
            out var invalidReason
        );

        var rawPoints = ScoringUtils.CalculateRawPoints(
            context.Score.BaseScore,
            effectiveScore,
            context.SongDifficulty.Stats.MaxScore,
            context.Point,
            context.Map.Rating,
            context.AccuracyCurve
        );

        RankedScore result = type switch
        {
            RankedScore.ERankedScoreType.Valid => CreateValidRankedScore(context, rankedScore, effectiveScore,
                rawPoints),
            RankedScore.ERankedScoreType.Accepted => CreateAcceptedRankedScore(context, rankedScore, effectiveScore,
                rawPoints),
            RankedScore.ERankedScoreType.Pending => CreatePendingRankedScore(context, rankedScore, effectiveScore,
                rawPoints),
            RankedScore.ERankedScoreType.Refused => CreateRefusedRankedScore(context, rankedScore, effectiveScore,
                rawPoints),
            RankedScore.ERankedScoreType.Invalid => CreateInvalidRankedScore(context, rankedScore, effectiveScore,
                invalidReason),
            _ => throw new UnreachableException()
        };
        if (rankedScore is not null && rankedScore.Type != type)
            result.EditedAt = DateTimeOffset.UtcNow;

        return result;
    }

    private static ValidRankedScore CreateValidRankedScore(
        RankedScoreTransformContext context, RankedScore? rankedScore, EffectiveScore effectiveScore,
        RawPoints rawPoints) => new()
    {
        Id = rankedScore?.Id ?? default,
        GuildId = context.Map.GuildId,
        ContextId = context.Map.ContextId,
        RankedMapId = context.Map.Id,
        SongDifficultyId = context.SongDifficulty.Id,
        PointId = context.Point.Id,
        PlayerId = context.Score.PlayerId,
        ScoreId = context.Score.Id,
        PrevScoreId = rankedScore?.PrevScoreId,
        IsSelected = rankedScore?.IsSelected ?? false,
        EffectiveScore = effectiveScore,
        RawPoints = rawPoints,
        Rank = rankedScore is PointGivingRankedScore pointGivingRankedScore ? pointGivingRankedScore.Rank : 0,
        EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt,
        Score = context.Score
    };

    private static AcceptedRankedScore CreateAcceptedRankedScore(
        RankedScoreTransformContext context, RankedScore? rankedScore, EffectiveScore effectiveScore,
        RawPoints rawPoints) => new()
    {
        Id = rankedScore?.Id ?? default,
        GuildId = context.Map.GuildId,
        ContextId = context.Map.ContextId,
        RankedMapId = context.Map.Id,
        SongDifficultyId = context.SongDifficulty.Id,
        PointId = context.Point.Id,
        PlayerId = context.Score.PlayerId,
        ScoreId = context.Score.Id,
        PrevScoreId = rankedScore?.PrevScoreId,
        IsSelected = rankedScore?.IsSelected ?? false,
        EffectiveScore = effectiveScore,
        RawPoints = rawPoints,
        Rank = rankedScore is PointGivingRankedScore pointGivingRankedScore ? pointGivingRankedScore.Rank : 0,
        EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt,
        Score = context.Score
    };

    private static PendingRankedScore CreatePendingRankedScore(
        RankedScoreTransformContext context, RankedScore? rankedScore, EffectiveScore effectiveScore,
        RawPoints rawPoints) => new()
    {
        Id = rankedScore?.Id ?? default,
        GuildId = context.Map.GuildId,
        ContextId = context.Map.ContextId,
        RankedMapId = context.Map.Id,
        SongDifficultyId = context.SongDifficulty.Id,
        PointId = context.Point.Id,
        PlayerId = context.Score.PlayerId,
        ScoreId = context.Score.Id,
        PrevScoreId = rankedScore?.PrevScoreId,
        IsSelected = rankedScore?.IsSelected ?? false,
        EffectiveScore = effectiveScore,
        RawPoints = rawPoints,
        EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt,
        Score = context.Score
    };

    private static RefusedRankedScore CreateRefusedRankedScore(
        RankedScoreTransformContext context, RankedScore? rankedScore, EffectiveScore effectiveScore,
        RawPoints rawPoints) => new()
    {
        Id = rankedScore?.Id ?? default,
        GuildId = context.Map.GuildId,
        ContextId = context.Map.ContextId,
        RankedMapId = context.Map.Id,
        SongDifficultyId = context.SongDifficulty.Id,
        PointId = context.Point.Id,
        PlayerId = context.Score.PlayerId,
        ScoreId = context.Score.Id,
        PrevScoreId = rankedScore?.PrevScoreId,
        IsSelected = rankedScore?.IsSelected ?? false,
        EffectiveScore = effectiveScore,
        RawPoints = rawPoints,
        EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt,
        Score = context.Score
    };

    private static InvalidRankedScore CreateInvalidRankedScore(
        RankedScoreTransformContext context, RankedScore? rankedScore, EffectiveScore effectiveScore,
        EInvalidReason invalidReason) => new()
    {
        Id = rankedScore?.Id ?? default,
        GuildId = context.Map.GuildId,
        ContextId = context.Map.ContextId,
        RankedMapId = context.Map.Id,
        SongDifficultyId = context.SongDifficulty.Id,
        PointId = context.Point.Id,
        PlayerId = context.Score.PlayerId,
        ScoreId = context.Score.Id,
        PrevScoreId = rankedScore?.PrevScoreId,
        IsSelected = rankedScore?.IsSelected ?? false,
        EffectiveScore = effectiveScore,
        InvalidReason = invalidReason,
        EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt,
        Score = context.Score
    };

    /// <summary>
    /// Processes ranked scores by grouping them by player, map and point.
    /// For each group, this method:
    /// <list type="bullet">
    ///     <item>
    ///         <description>Finds the highest-scoring entry (using default comparison)</description>
    ///     </item>
    ///     <item>
    ///         <description>Clears selection from all persisted scores</description>
    ///     </item>
    ///     <item>
    ///         <description>Sets only the best score as selected</description>
    ///     </item>
    /// </list>
    /// This ensures that for each (PlayerId, RankedMapId, PointId) combination, only one score is marked as selected.
    /// </summary>
    /// <param name="rankedScores">Collection of ranked scores to process</param>
    /// <returns>Processed collection of ranked scores with appropriate selection state</returns>
    internal static IEnumerable<RankedScore> SetStateForBestRankedScorePerGroup(IEnumerable<RankedScore> rankedScores)
        => rankedScores
            .GroupBy(x => (x.PlayerId, x.RankedMapId, x.PointId))
            .SelectMany(group => group.Max() switch
            {
                null => throw new InvalidOperationException("Group should contain at least one element."),
                var best => group.Select(x => x == best ? SelectRankedScore(x) : DeselectRankedScore(x))
            });

    private static RankedScore DeselectRankedScore(RankedScore rankedScore)
    {
        rankedScore.IsSelected = false;
        return rankedScore;
    }

    private static RankedScore SelectRankedScore(RankedScore rankedScore)
    {
        rankedScore.IsSelected = true;
        return rankedScore;
    }

    // Versioned keys keep late cache fills isolated from current settings.
    private static string PlayerContextsCacheKey(PlayerId playerId, long settingsVersion)
        => $"ContextWithPointsForPlayer_{playerId}_{settingsVersion}";

    private static ValueTask<Context[]> GetContextWithPointsForPlayerAsync(
        PlayerId playerId, long settingsVersion, HybridCache cache, IServiceScopeFactory scopeFactory,
        CancellationToken token)
        => cache.GetOrCreateAsync(PlayerContextsCacheKey(playerId, settingsVersion),
            (scopeFactory, playerId),
            async static (state, cancellationToken) =>
            {
                await using var scope = state.scopeFactory.CreateAsyncScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<ServerDbContext>();

                return await _getContextWithPointsForPlayerQuery(dbContext, state.playerId)
                    .ToArrayAsync(cancellationToken);
            }, _cacheEntryOptions, tags: _cacheTags, cancellationToken: token);
}