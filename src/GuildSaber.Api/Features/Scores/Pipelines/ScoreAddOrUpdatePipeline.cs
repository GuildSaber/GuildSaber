using System.Diagnostics;
using System.Linq.Expressions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Calculations;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using EInvalidReason = GuildSaber.Database.Models.Server.RankedScores.InvalidRankedScore.EInvalidReason;

namespace GuildSaber.Api.Features.Scores.Pipelines;

public sealed partial class ScoreAddOrUpdatePipeline(
    ServerDbContext dbContext,
    IServiceScopeFactory scopeFactory,
    HybridCache cache,
    PointCurveService pointCurves,
    MemberStatsPipeline members)
{
    private const int CurveRefreshBatchSize = 16;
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

    private static readonly Expression<Func<RankedMap, MapForRanking>> _mapForRanking = map =>
        new MapForRanking(map.Id, map.GuildId, map.ContextId, map.Requirements, map.Rating.DiffStar,
            map.MapVersions
                .Select(version => new DifficultyForRanking(
                    version.SongDifficultyId, version.SongDifficulty.Stats.MaxScore))
                .ToArray());

    public ValueTask ClearPlayerCacheAsync(PlayerId playerId, CancellationToken token = default)
        => cache.RemoveAsync(PlayerContextsCacheKey(playerId, pointCurves.SettingsVersion), token);

    /// <remarks>
    ///     There is codebase assumption that all scores going in are stored and updated by default, don't change this
    ///     behavior.
    /// </remarks>
    public async Task<PipelineResult> ExecuteAsync(
        AbstractScore scoreToAdd, bool refreshCurveBenchmarks = false, CancellationToken token = default)
    {
        var previous = new Dictionary<ScoreId, StoredScore>();
        SongDifficultyId[] difficulties = [scoreToAdd.SongDifficultyId];

        await SaveScoresAsync([scoreToAdd], difficulties, dbContext, previous, token);

        return await RankScoresAsync(scoreToAdd.PlayerId, difficulties, previous, null,
            refreshCurveBenchmarks ? ERankingMode.RefreshCurveBenchmarks : ERankingMode.Inline, token);
    }

    public Task<PipelineResult> RecalculateAsync(AbstractScore score, GuildId? guildId, CancellationToken token)
        => RankScoresAsync(score.PlayerId, [score.SongDifficultyId], null, guildId,
            ERankingMode.RefreshCurveBenchmarks, token);

    internal Task<PipelineResult> RecalculateAsync(
        PlayerId playerId, SongDifficultyId[] difficultyIds, CancellationToken token)
        => RankScoresAsync(playerId, difficultyIds, null, null, ERankingMode.RefreshCurveBenchmarks, token);

    private async Task<PipelineResult> RankScoresAsync(
        PlayerId playerId, SongDifficultyId[] difficultyIds, IReadOnlyDictionary<ScoreId, StoredScore>? previous,
        GuildId? guildId, ERankingMode mode, CancellationToken token)
    {
        // A connection failure can hide a successful commit. A retry may see no further changes.
        var refreshes = new HashSet<(RankedMapId MapId, PointId PointId)>();
        var result = await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (pipeline: this, playerId, difficultyIds, previous, guildId, mode, refreshes),
            static (state, token) => state.pipeline.RecalculateRankedScoresAsync(
                state.playerId, state.difficultyIds, state.previous, state.guildId, state.mode, state.refreshes, token),
            token);

        // A heavy import runs these jobs inline. Finish independent chunks even when one map fails.
        List<Exception>? failures = null;

        foreach (var point in refreshes.GroupBy(x => x.PointId, x => x.MapId))
        foreach (var maps in point.Chunk(CurveRefreshBatchSize))
            try
            {
                await pointCurves.QueueRefreshAsync(maps, point.Key, token);
            }
            catch (Exception error) when (error is not OperationCanceledException && !token.IsCancellationRequested)
            {
                (failures ??= []).Add(error);
            }

        if (failures is not null)
        {
            // Ranking committed, but the caller will never receive these contexts for its normal refresh.
            foreach (var context in result.RankedContexts)
                await members.RefreshAsync(playerId, context, token);

            throw new AggregateException(failures).Flatten();
        }

        return result;
    }

    private async Task<PipelineResult> RecalculateRankedScoresAsync(
        PlayerId playerId, SongDifficultyId[] difficultyIds, IReadOnlyDictionary<ScoreId, StoredScore>? previous,
        GuildId? guildId, ERankingMode mode, HashSet<(RankedMapId, PointId)> refreshes,
        CancellationToken token)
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

            return new PipelineResult(guildId is null ? contextsWithPoints : []);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(token);

        try
        {
            var deferRanks = mode == ERankingMode.DeferRanks;

            await RankedScoreUpdateRankPipeline.LockPlayerAndMapsAsync(playerId, rankedMapIds, dbContext, deferRanks,
                token);

            // Another worker can finish a point backfill while we wait for the map locks. Check the
            // attachments and row versions in the same statement that rechecks the map requirements.
            var versions = contextsWithPoints
                .SelectMany(context => context.Points)
                .Select(point => point.Version)
                .Distinct()
                .ToArray();
            var locked = await targets
                .Where(x => ((IEnumerable<RankedMapId>)rankedMapIds).Contains(x.Id))
                .Select(map => new
                {
                    Map = _mapForRanking.Invoke(map),
                    PointCount = map.Context.Points.Count,
                    Changed = map.Context.Points.Any(point => !((IEnumerable<uint>)versions).Contains(point.Version))
                })
                .ToArrayAsync(token);
            var currentSettingsVersion = pointCurves.SettingsVersion;

            if (settingsVersion != currentSettingsVersion || locked.Any(item =>
                    item.Changed || !contextsWithPoints.Any(context =>
                        context.Id == item.Map.ContextId && context.Points.Count == item.PointCount)))
            {
                contextsWithPoints = await _getContextWithPointsForPlayerQuery(dbContext, playerId)
                    .ToArrayAsync(token);
                await cache.SetAsync(PlayerContextsCacheKey(playerId, currentSettingsVersion),
                    contextsWithPoints, _cacheEntryOptions, _cacheTags, token);
            }

            if (guildId.HasValue)
                contextsWithPoints = contextsWithPoints.Where(x => x.GuildId == guildId).ToArray();

            var rankedMaps = locked.Select(item => item.Map).ToArray();
            var rankingContext = await PrepareScoreRankingContextAsync(
                playerId, rankedMaps, contextsWithPoints, dbContext, previous, token);

            HashSet<RankedMapId>? changedMaps = deferRanks ? [] : null;
            var rankedScores = await RankAndSaveScoresAsync(rankingContext, dbContext, changedMaps, token);

            if (changedMaps is null)
                await RankedScoreUpdateRankPipeline.UpdateLockedMapRanksAsync(
                    rankedMaps.Select(x => x.Id), dbContext, null, token);
            else if (changedMaps.Count > 0)
                await PendingMapRankPipeline.QueueAsync(changedMaps.ToArray(), dbContext, token);

            foreach (var group in rankedScores.GroupBy(x => (x.RankedMapId, x.PointId)))
                if (ShouldRefreshCurve(rankingContext, group.Key, group, mode == ERankingMode.RefreshCurveBenchmarks))
                    refreshes.Add(group.Key);

            await transaction.CommitAsync(token);

            var impacted = contextsWithPoints
                .Where(context => rankedMaps.Any(map => map.ContextId == context.Id))
                .ToArray();

            return new PipelineResult(guildId is null ? contextsWithPoints : impacted)
            {
                RankedContexts = impacted
            };
        }
        finally
        {
            // A retried transaction must start without entities from its rolled-back attempt.
            dbContext.ChangeTracker.Clear();
        }
    }

    private static async Task<RankedScore[]> RankAndSaveScoresAsync(
        ScoreRankingContext context, ServerDbContext dbContext, HashSet<RankedMapId>? changedMaps,
        CancellationToken token)
    {
        var comparer = RankedScore.CreateComparer(rank =>
        {
            var score = context.Scores[rank.ScoreId];

            return (score.IsBeatLeader, score.BeatLeaderScoreId);
        });
        var rankedScores = SetStateForBestRankedScorePerGroup(RecalculateRankedScores(context), comparer)
            .ToArray();
        var existing = context.ExistingRankedScores.ToDictionary(x => x.Id);

        // A replay still evaluates every candidate, but only changed rows need a write.
        foreach (var rankedScore in rankedScores)
        {
            if (existing.TryGetValue(rankedScore.Id, out var current)
                && current.GetType() == rankedScore.GetType()
                && current.IsSelected == rankedScore.IsSelected
                && current.EffectiveScore == rankedScore.EffectiveScore
                && (current as ScoredRankedScore)?.RawPoints == (rankedScore as ScoredRankedScore)?.RawPoints
                && (current as InvalidRankedScore)?.InvalidReason == (rankedScore as InvalidRankedScore)?.InvalidReason)
                continue;

            if (rankedScore is PointGivingRankedScore { IsSelected: true }
                || current is PointGivingRankedScore { IsSelected: true })
                changedMaps?.Add(rankedScore.RankedMapId);

            dbContext.RankedScores.Update(rankedScore);
        }

        await dbContext.SaveChangesAsync(token);
        return rankedScores;
    }

    private static async Task<ScoreRankingContext> PrepareScoreRankingContextAsync(
        PlayerId playerId, MapForRanking[] rankedMaps, Context[] contextsWithPointsForPlayer,
        ServerDbContext dbContext, IReadOnlyDictionary<ScoreId, StoredScore>? previous, CancellationToken token)
    {
        if (rankedMaps.Length == 0)
            return new ScoreRankingContext([], [], [], [], [], previous);

        var rankedMapsIds = rankedMaps
            .Select(x => x.Id)
            .ToArray();

        var rankedScores = await dbContext.RankedScores
            .Where(x =>
                x.PlayerId == playerId
                && ((IEnumerable<RankedMapId>)rankedMapsIds).Contains(x.RankedMapId))
            .ToArrayAsync(token);

        var songDifficultyIds = rankedMaps
            .SelectMany(x => x.Difficulties)
            .Select(x => x.Id)
            .Distinct()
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
                    && ((IEnumerable<PointId>)pointIds).Contains(x.PointId))
                .Select(x => new { x.RankedMapId, x.PointId, x.Curve, x.BenchmarkAccuracies })
                .ToDictionaryAsync(x => (x.RankedMapId, x.PointId),
                    x => new CurveForRanking(x.Curve, x.BenchmarkAccuracies), token);
        var points = contextsWithPointsForPlayer.ToDictionary(
            x => x.Id,
            x => x.Points
                .Select(p => new PointForRanking(p.Id, p.CurveSettings, p.ModifierValues))
                .ToArray());

        return new ScoreRankingContext(rankedMaps, rankedScores, points, scores, curves, previous);
    }

    private static Task<Dictionary<ScoreId, ScoreForRanking>> GetScoresForRankingAsync(
        IEnumerable<PlayerId> playerIds, IEnumerable<SongDifficultyId> difficultyIds, IEnumerable<GuildId> guildIds,
        ServerDbContext dbContext, CancellationToken token)
        => dbContext.Scores
            .Where(x => playerIds.Contains(x.PlayerId) && difficultyIds.Contains(x.SongDifficultyId))
            .Select(x => new ScoreForRanking(
                x.Id, x.PlayerId, x.SongDifficultyId, x.SetAt,
                x.Type == AbstractScore.EScoreType.BeatLeader,
                x.Type == AbstractScore.EScoreType.BeatLeader ? ((BeatLeaderScore)x).BeatLeaderScoreId : null,
                new ScoringUtils.ScoreInput(x.BaseScore, x.Modifiers, x.IsFullCombo,
                    x.Statistics != null && x.Statistics.WinTracker.PauseStatistics != null
                        ? x.Statistics.WinTracker.PauseStatistics.TotalPauseDuration
                        : null),
                x.Statistics == null ? null : x.Statistics.WinTracker.IsWin,
                x.Verdicts
                    .Where(verdict => guildIds.Contains(verdict.GuildId))
                    .Select(verdict => new GuildVerdict(verdict.GuildId, verdict.Decision))
                    .ToArray()))
            .AsSingleQuery()
            .ToDictionaryAsync(x => x.Id, token);

    private static bool ShouldRefreshCurve(
        ScoreRankingContext context,
        (RankedMapId MapId, PointId PointId) key,
        IEnumerable<RankedScore> candidates,
        bool refreshCurveBenchmarks)
    {
        var (mapId, pointId) = key;
        var map = context.Maps.Single(x => x.Id == mapId);
        var point = context.Points[map.ContextId].First(x => x.Id == pointId);

        if (point.CurveSettings is not
            { AccuracyBonusRatio: > 0, MapCurvePolicy: PointCurvePolicy.ScoreDerivedMapCurve })
            return false;

        var curve = context.Curves.GetValueOrDefault(key);
        var benchmarks = curve?.BenchmarkAccuracies ?? [];
        var current = BestAccuracy(context, candidates, map, pointId, false);

        // A missing override still needs bootstrapping when an existing score is replayed.
        if (curve is null) return current is not null;

        var previous = BestAccuracy(context, context.ExistingRankedScores, map, pointId,
            true, refreshCurveBenchmarks ? benchmarks : null);

        // A previous import can commit a new benchmark and lose the queued refresh. A concurrent
        // curve job can also rank this play between the raw write and the player's own ranking pass.
        if (!refreshCurveBenchmarks
            && Nullable.Equals(previous, current)
            && (current is null || benchmarks.Contains(current.Value)))
            return false;

        // Only an entrant or a disappearing benchmark can affect a full benchmark set.
        return benchmarks.Length < point.CurveSettings.RunnerUpRewardFractions.Length + 1
               || previous >= benchmarks[^1]
               || current > benchmarks[^1];
    }

    private static double? BestAccuracy(
        ScoreRankingContext context, IEnumerable<RankedScore> entries, MapForRanking map, PointId pointId,
        bool beforeUpdate, double[]? formerBenchmarks = null)
    {
        double? best = null;
        DifficultyForRanking? difficulty = null;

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
                difficulty = map.Difficulties.FirstOrDefault(x => x.Id == entry.SongDifficultyId);

            if (difficulty is null
                || !Accuracy.From(score.BaseScore, difficulty.MaxScore)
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

        return context.Scores.TryGetValue(scoreId, out var score) ? (score.Input.BaseScore, score.IsWin) : null;
    }

    private static IEnumerable<RankedScore> RecalculateRankedScores(
        ScoreRankingContext rankingContext)
    {
        var byDifficulty = rankingContext.Scores.Values.ToLookup(x => x.SongDifficultyId);
        var existing = rankingContext.ExistingRankedScores.ToLookup(x => (x.ScoreId, x.RankedMapId, x.PointId));

        // Ranked scores do not distinguish play modes. Process each difficulty once per map.
        foreach (var rankedMap in rankingContext.Maps)
        foreach (var difficulty in rankedMap.Difficulties.DistinctBy(x => x.Id))
        foreach (var point in rankingContext.Points[rankedMap.ContextId])
        foreach (var score in byDifficulty[difficulty.Id])
        {
            var transformContext = new RankedScoreTransformContext(
                rankedMap,
                difficulty,
                point,
                score,
                rankingContext.Curves.GetValueOrDefault((rankedMap.Id, point.Id))?.Curve,
                score.Verdicts.FirstOrDefault(x => x.GuildId == rankedMap.GuildId)?.Decision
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
            context.Score.Input.BaseScore,
            context.Score.Input.Modifiers,
            context.Point.ModifierValues
        );

        var type = ScoringUtils.RecalculateRankedScoreType(
            context.Verdict,
            context.Score.Input,
            context.Map.Requirements,
            context.SongDifficulty.MaxScore,
            out var invalidReason
        );

        var rawPoints = ScoringUtils.CalculateRawPoints(
            context.Score.Input.BaseScore,
            context.SongDifficulty.MaxScore,
            context.Point.CurveSettings,
            context.Map.DiffStar,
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
        RawPoints rawPoints)
    {
        return new ValidRankedScore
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
            EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt
        };
    }

    private static AcceptedRankedScore CreateAcceptedRankedScore(
        RankedScoreTransformContext context, RankedScore? rankedScore, EffectiveScore effectiveScore,
        RawPoints rawPoints)
    {
        return new AcceptedRankedScore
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
            EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt
        };
    }

    private static PendingRankedScore CreatePendingRankedScore(
        RankedScoreTransformContext context, RankedScore? rankedScore, EffectiveScore effectiveScore,
        RawPoints rawPoints)
    {
        return new PendingRankedScore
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
            EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt
        };
    }

    private static RefusedRankedScore CreateRefusedRankedScore(
        RankedScoreTransformContext context, RankedScore? rankedScore, EffectiveScore effectiveScore,
        RawPoints rawPoints)
    {
        return new RefusedRankedScore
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
            EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt
        };
    }

    private static InvalidRankedScore CreateInvalidRankedScore(
        RankedScoreTransformContext context, RankedScore? rankedScore, EffectiveScore effectiveScore,
        EInvalidReason invalidReason)
    {
        return new InvalidRankedScore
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
            EditedAt = rankedScore?.EditedAt ?? context.Score.SetAt
        };
    }

    /// <summary>
    ///     Processes ranked scores by grouping them by player, map and point.
    ///     For each group, this method:
    ///     <list type="bullet">
    ///         <item>
    ///             <description>Finds the highest-scoring entry (using default comparison)</description>
    ///         </item>
    ///         <item>
    ///             <description>Clears selection from all persisted scores</description>
    ///         </item>
    ///         <item>
    ///             <description>Sets only the best score as selected</description>
    ///         </item>
    ///     </list>
    ///     This ensures that for each (PlayerId, RankedMapId, PointId) combination, only one score is marked as selected.
    /// </summary>
    /// <param name="rankedScores">Collection of ranked scores to process</param>
    /// <param name="comparer">Ordering for projected scores. The default uses the loaded score navigation.</param>
    /// <returns>Processed collection of ranked scores with appropriate selection state</returns>
    internal static IEnumerable<RankedScore> SetStateForBestRankedScorePerGroup(
        IEnumerable<RankedScore> rankedScores, IComparer<RankedScore>? comparer = null)
        => rankedScores
            .GroupBy(x => (x.PlayerId, x.RankedMapId, x.PointId))
            .SelectMany(group => group.Max(comparer) switch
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
            }, _cacheEntryOptions, _cacheTags, token);

    private enum ERankingMode
    {
        Inline,
        DeferRanks,
        RefreshCurveBenchmarks
    }

    private sealed record GuildVerdict(GuildId GuildId, ScoreVerdictDecision Decision);

    private sealed record ScoreForRanking(
        ScoreId Id,
        PlayerId PlayerId,
        SongDifficultyId SongDifficultyId,
        DateTimeOffset SetAt,
        bool IsBeatLeader,
        BeatLeaderScoreId? BeatLeaderScoreId,
        ScoringUtils.ScoreInput Input,
        bool? IsWin,
        IReadOnlyList<GuildVerdict> Verdicts
    );

    private sealed record DifficultyForRanking(SongDifficultyId Id, MaxScore MaxScore);

    private sealed record MapForRanking(
        RankedMapId Id,
        GuildId GuildId,
        ContextId ContextId,
        RankedMapRequirements Requirements,
        DifficultyStar DiffStar,
        DifficultyForRanking[] Difficulties);

    private sealed record PointForRanking(
        PointId Id,
        CurveSettings CurveSettings,
        ModifierValues ModifierValues);

    private sealed record CurveForRanking(CustomCurve Curve, double[] BenchmarkAccuracies);

    private sealed record ScoreRankingContext(
        MapForRanking[] Maps,
        RankedScore[] ExistingRankedScores,
        Dictionary<ContextId, PointForRanking[]> Points,
        Dictionary<ScoreId, ScoreForRanking> Scores,
        Dictionary<(RankedMapId, PointId), CurveForRanking> Curves,
        IReadOnlyDictionary<ScoreId, StoredScore>? PreviousScores = null
    );

    private sealed record RankedScoreTransformContext(
        MapForRanking Map,
        DifficultyForRanking SongDifficulty,
        PointForRanking Point,
        ScoreForRanking Score,
        CustomCurve? AccuracyCurve,
        ScoreVerdictDecision? Verdict
    );

    /// <param name="ImpactedContextsWithPoints">
    ///     All memberships for a player refresh, or only affected contexts for a guild-scoped recalculation.
    /// </param>
    public readonly record struct PipelineResult(Context[] ImpactedContextsWithPoints)
    {
        /// <summary>Contexts with a matching ranked map. Live scores only need to refresh these memberships.</summary>
        internal Context[] RankedContexts { get; init; } = [];
    }
}