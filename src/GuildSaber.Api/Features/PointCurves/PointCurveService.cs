using System.Data;
using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.PointCurves.Http;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Calculations;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using NpgsqlTypes;

namespace GuildSaber.Api.Features.PointCurves;

public sealed class PointCurveService(
    ServerDbContext db,
    TimeProvider clock,
    IHeavyBackgroundTaskQueue queue,
    IServiceScopeFactory scopes,
    HybridCache cache,
    IHostApplicationLifetime? lifetime = null)
{
    private const string MapPointSql =
        $$"""
          SELECT 1 FROM "{{nameof(ServerDbContext.Points)}}" p
          JOIN "{{nameof(ServerDbContext.RankedMaps)}}" m ON m."{{nameof(RankedMap.GuildId)}}" = p."{{nameof(Point.GuildId)}}"
          WHERE p."{{nameof(Point.Id)}}" = {0} AND m."{{nameof(RankedMap.Id)}}" = {1} AND m."{{nameof(RankedMap.ContextId)}}" = {2}
          """;

    private const int RankedMapBatchSize = 128;
    private const int MaxPreviewAccuracies = 256;
    private static readonly double[] _defaultPreviewAccuracies = [0, 0.5, 0.9, 1];
    public const double SamplingTolerance = 0.001;
    private static readonly ConditionalWeakTable<HybridCache, StrongBox<long>> _settingsVersions = new();

    // Take the best eligible accuracy per player before applying the per-map limit. Match Accuracy.From
    // followed by normalization for exact benchmark comparisons.
    private static readonly string _benchmarksSql =
        $$"""
          SELECT input.id AS "MapId", ARRAY(
               SELECT "Accuracy" AS "Value"
               FROM (
                   SELECT (score."{{nameof(AbstractScore.BaseScore)}}"::double precision / difficulty."Stats_MaxScore" * 100) / 100 AS "Accuracy",
                       ROW_NUMBER() OVER (
                           PARTITION BY ranked."{{nameof(RankedScore.PlayerId)}}"
                           ORDER BY (score."{{nameof(AbstractScore.BaseScore)}}"::double precision / difficulty."Stats_MaxScore" * 100) / 100 DESC,
                               score."{{nameof(AbstractScore.Id)}}"
                       ) AS n
                   FROM "{{nameof(ServerDbContext.RankedScores)}}" ranked
                   JOIN "{{nameof(ServerDbContext.Scores)}}" score ON score."{{nameof(AbstractScore.Id)}}" = ranked."{{nameof(RankedScore.ScoreId)}}"
                   JOIN "{{nameof(ServerDbContext.SongDifficulties)}}" difficulty
                       ON difficulty."{{nameof(SongDifficulty.Id)}}" = score."{{nameof(AbstractScore.SongDifficultyId)}}"
                   WHERE ranked."{{nameof(RankedScore.RankedMapId)}}" = input.id
                       AND ranked."{{nameof(RankedScore.PointId)}}" = {1}
                       AND ranked."{{nameof(RankedScore.Type)}}" IN ({{(int)RankedScore.ERankedScoreType.Valid}}, {{(int)RankedScore.ERankedScoreType.Accepted}})
                       AND difficulty."Stats_MaxScore" > 0
                       AND score."WinTracker_IsWin" IS DISTINCT FROM false
                       AND score."{{nameof(AbstractScore.BaseScore)}}" > 0
                       AND score."{{nameof(AbstractScore.BaseScore)}}" <= difficulty."Stats_MaxScore"
                       AND EXISTS (
                           SELECT 1
                           FROM "{{nameof(ServerDbContext.MapVersions)}}" version
                           WHERE version."{{nameof(MapVersion.RankedMapId)}}" = ranked."{{nameof(RankedScore.RankedMapId)}}"
                               AND version."{{nameof(MapVersion.SongDifficultyId)}}" = ranked."{{nameof(RankedScore.SongDifficultyId)}}"
                       )
                       AND EXISTS (
                           SELECT 1
                           FROM "{{nameof(ServerDbContext.ContextMembers)}}" member
                           WHERE member."{{nameof(ContextMember.ContextId)}}" = ranked."{{nameof(RankedScore.ContextId)}}"
                               AND member."{{nameof(ContextMember.PlayerId)}}" = ranked."{{nameof(RankedScore.PlayerId)}}"
                       )
               ) players
               WHERE n = 1
               ORDER BY "Accuracy" DESC
               LIMIT {2}
          ) AS "Accuracies"
          FROM unnest({0}) AS input(id)
          """;

    private static readonly string _saveCurveSql =
        $$"""
          INSERT INTO "{{nameof(ServerDbContext.RankedMapPointCurves)}}" AS current
              ("{{nameof(RankedMapPointCurve.RankedMapId)}}", "{{nameof(RankedMapPointCurve.PointId)}}",
               "{{nameof(RankedMapPointCurve.Curve)}}", "{{nameof(RankedMapPointCurve.BenchmarkAccuracies)}}", "{{nameof(RankedMapPointCurve.UpdatedAt)}}")
          VALUES ({0}, {1}, {2}, {3}, {4})
          ON CONFLICT ("{{nameof(RankedMapPointCurve.RankedMapId)}}", "{{nameof(RankedMapPointCurve.PointId)}}") DO UPDATE
          SET "{{nameof(RankedMapPointCurve.Curve)}}" = EXCLUDED."{{nameof(RankedMapPointCurve.Curve)}}",
              "{{nameof(RankedMapPointCurve.BenchmarkAccuracies)}}" = EXCLUDED."{{nameof(RankedMapPointCurve.BenchmarkAccuracies)}}",
              "{{nameof(RankedMapPointCurve.UpdatedAt)}}" = EXCLUDED."{{nameof(RankedMapPointCurve.UpdatedAt)}}"
          WHERE ARRAY(
              SELECT ARRAY[sample[0], sample[1]] FROM unnest(current."{{nameof(RankedMapPointCurve.Curve)}}") AS sample
          ) IS DISTINCT FROM ARRAY(
              SELECT ARRAY[sample[0], sample[1]] FROM unnest(EXCLUDED."{{nameof(RankedMapPointCurve.Curve)}}") AS sample
          )
          """;

    private static readonly string _updateBenchmarksSql =
        $$"""
          UPDATE "{{nameof(ServerDbContext.RankedMapPointCurves)}}"
          SET "{{nameof(RankedMapPointCurve.BenchmarkAccuracies)}}" = {3}, "{{nameof(RankedMapPointCurve.UpdatedAt)}}" = {4}
          WHERE "{{nameof(RankedMapPointCurve.RankedMapId)}}" = {0} AND "{{nameof(RankedMapPointCurve.PointId)}}" = {1}
              AND ARRAY(
                  SELECT ARRAY[sample[0], sample[1]] FROM unnest("{{nameof(RankedMapPointCurve.Curve)}}") AS sample
              ) IS NOT DISTINCT FROM ARRAY(
                  SELECT ARRAY[sample[0], sample[1]] FROM unnest({2}) AS sample
              )
          """;

    private readonly StrongBox<long> _settingsVersion =
        _settingsVersions.GetValue(cache, static _ => new StrongBox<long>());

    // A client disconnect after commit must not cancel the cache invalidation or queued recalculation.
    private readonly CancellationToken _stoppingToken = lifetime?.ApplicationStopping ?? CancellationToken.None;

    internal long SettingsVersion => Volatile.Read(ref _settingsVersion.Value);

    public async Task<Result<PointCurveResponses.Settings, PointCurveError>> GetSettingsAsync(
        GuildId guildId, PointId pointId, CancellationToken token)
        => await db.Points
            .Where(x => x.Id == pointId && x.GuildId == guildId)
            .Select(x => x.CurveSettings.Map())
            .SingleOrDefaultAsync(token) is { } settings
            ? settings
            : Failure<PointCurveResponses.Settings, PointCurveError>(new PointCurveError.NotFound());

    public async Task<Result<PointCurveResponses.Settings, PointCurveError>> UpdateSettingsAsync(
        GuildId guildId, PointId pointId, PointCurveRequests.UpdateSettings request, CancellationToken token)
    {
        if (!ValidateSettings(request).TryGetValue(out var settings, out var error))
            return Failure<PointCurveResponses.Settings, PointCurveError>(
                new PointCurveError.Validation("curveSettings", error));

        var updated = await db.ExecuteVerifiedTransactionAsync(
            (service: this, guildId, pointId, settings),
            static (state, token) => state.service.SaveSettingsAsync(
                state.guildId, state.pointId, state.settings, token),
            static (db, state, token) => LockPointForUpdateAsync(db, state.guildId, state.pointId, token),
            IsolationLevel.ReadCommitted, token);

        if (updated.TryGetError(out var updateError))
            return Failure<PointCurveResponses.Settings, PointCurveError>(updateError);

        await QueuePointRecalculationAsync(pointId);

        return settings.Map();
    }

    internal async Task QueuePointRecalculationAsync(PointId pointId, ContextId? contextId = null)
    {
        await cache.RemoveByTagAsync(ScoreAddOrUpdatePipeline.PlayerContextsCacheTag, _stoppingToken);
        Interlocked.Increment(ref _settingsVersion.Value);

        await QueueAsync(async cancellationToken =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<ServerDbContext>();
            var pipeline = scope.ServiceProvider.GetRequiredService<MapPointCurvePipeline>();
            var memberStatsPipeline = scope.ServiceProvider.GetRequiredService<MemberStatsPipeline>();
            long cursor = 0;

            while (true)
            {
                var afterMapId = new RankedMapId(cursor);
                var maps = await database.RankedMaps
                    .Where(x =>
                        x.Id > afterMapId
                        && (contextId == null || x.ContextId == contextId)
                        && x.Context.Points.Any(p => p.Id == pointId)
                        && (x.RankedScores.Any(s => s.PointId == pointId)
                            || database.RankedMapPointCurves.Any(c =>
                                c.RankedMapId == x.Id && c.PointId == pointId)
                            || x.MapVersions.Any(v => database.Scores.Any(s =>
                                s.SongDifficultyId == v.SongDifficultyId
                                && database.ContextMembers.Any(m =>
                                    m.ContextId == x.ContextId && m.PlayerId == s.PlayerId)))))
                    .OrderBy(x => x.Id)
                    .Select(x => x.Id)
                    .Take(RankedMapBatchSize)
                    .ToArrayAsync(cancellationToken);

                if (maps.Length == 0)
                    break;

                // Re-saving a point resumes interrupted backfills. The worker checks the latest policy per map.
                foreach (var mapId in maps)
                    await pipeline.ExecuteAsync(
                        mapId, pointId, regenerate: true, refreshMemberStats: false, token: cancellationToken);

                cursor = maps[^1].Value;
            }

            await memberStatsPipeline.RecalculateForPointAsync(pointId, contextId, cancellationToken);
        }, _stoppingToken);
    }

    private async Task<UnitResult<PointCurveError>> SaveSettingsAsync(
        GuildId guildId, PointId pointId, CurveSettings settings, CancellationToken token)
    {
        db.ChangeTracker.Clear();

        await LockPointForUpdateAsync(db, guildId, pointId, token);

        var point = await db.Points
            .AsTracking()
            .SingleOrDefaultAsync(x => x.Id == pointId && x.GuildId == guildId, token);

        if (point is null)
            return Failure<PointCurveError>(new PointCurveError.NotFound());

        var clearOverrides = point.CurveSettings.MapCurvePolicy != settings.MapCurvePolicy
                             || !point.CurveSettings.RunnerUpRewardFractions.AsSpan()
                                 .SequenceEqual(settings.RunnerUpRewardFractions);

        point.CurveSettings = settings;
        await db.SaveChangesAsync(token);
        db.ChangeTracker.Clear();

        if (clearOverrides)
            await db.RankedMapPointCurves
                .Where(x => x.PointId == pointId)
                .ExecuteDeleteAsync(token);

        return UnitResult.Success<PointCurveError>();
    }

    public async Task<Result<PointCurveResponses.Curve, PointCurveError>> GetAsync(
        ContextId contextId, RankedMapId mapId, PointId pointId, CancellationToken token)
        => await LoadAsync(contextId, mapId, pointId, token) is { } scope
            ? PointCurveMappers.Response(scope.Settings, scope.Override)
            : Failure<PointCurveResponses.Curve, PointCurveError>(new PointCurveError.NotFound());

    public async Task<Result<PointCurveResponses.Curve, PointCurveError>> PutAsync(
        ContextId contextId, RankedMapId mapId, PointId pointId,
        PointCurveRequests.PutCurve request, CancellationToken token)
    {
        if (request.Points is not { Length: >= 2 and <= AccuracyCurveMath.MaximumPoints })
            return Failure<PointCurveResponses.Curve, PointCurveError>(
                new PointCurveError.Validation("points", "An accuracy curve requires 2..256 samples."));

        if (!AccuracyCurveMath.Validate(Array.ConvertAll(request.Points, x => new CurvePoint(x.X, x.Y)))
                .TryGetValue(out var curve, out var error))
            return Failure<PointCurveResponses.Curve, PointCurveError>(
                new PointCurveError.Validation("points", error));

        return await EditAsync(contextId, mapId, pointId, curve, token);
    }

    public Task<Result<PointCurveResponses.Curve, PointCurveError>> DeleteAsync(
        ContextId contextId, RankedMapId mapId, PointId pointId, CancellationToken token)
        => EditAsync(contextId, mapId, pointId, null, token);

    private async Task<Result<PointCurveResponses.Curve, PointCurveError>> EditAsync(
        ContextId contextId, RankedMapId mapId, PointId pointId, CustomCurve? curve, CancellationToken token)
    {
        var result = await db.ExecuteVerifiedTransactionAsync(
            (service: this, contextId, mapId, pointId, curve),
            static (state, token) => state.service.EditUnderLockAsync(
                state.contextId, state.mapId, state.pointId, state.curve, token),
            static (db, state, token) => db.Database.ExecuteSqlAsync(
                FormattableStringFactory.Create(MapPointSql + " FOR NO KEY UPDATE OF p",
                    state.pointId.Value, state.mapId.Value, state.contextId.Value), token),
            IsolationLevel.ReadCommitted, token);

        if (!result.TryGetValue(out var edit, out var error))
            return Failure<PointCurveResponses.Curve, PointCurveError>(error);

        if (edit.Changed)
            await QueueRecalculationAsync(mapId, pointId, false, token: _stoppingToken);

        return edit.Response;
    }

    private async Task<Result<CurveEdit, PointCurveError>> EditUnderLockAsync(
        ContextId contextId, RankedMapId mapId, PointId pointId, CustomCurve? curve, CancellationToken token)
    {
        // Lock the point first. A synced removal can still need this map while a settings update
        // waits to clear overrides on the other map. KEY SHARE keeps the map alive through publication.
        const string lockEdit = $$"""
                                  {{MapPointSql}} FOR SHARE OF p;
                                  SELECT 1 FROM "{{nameof(ServerDbContext.RankedMaps)}}"
                                  WHERE "{{nameof(RankedMap.Id)}}" = {1} AND "{{nameof(RankedMap.ContextId)}}" = {2}
                                  FOR KEY SHARE
                                  """;

        await db.Database.ExecuteSqlAsync(
            FormattableStringFactory.Create(lockEdit, pointId.Value, mapId.Value, contextId.Value), token);

        var scope = await LoadAsync(contextId, mapId, pointId, token);

        if (scope is null)
            return Failure<CurveEdit, PointCurveError>(new PointCurveError.NotFound());

        if (scope.Settings.MapCurvePolicy != PointCurvePolicy.EditableMapCurve)
            return Failure<CurveEdit, PointCurveError>(
                new PointCurveError.ReadOnly("This point's map curves are not editable."));

        var changed = await SaveAsync(scope, curve, [], token);
        var updated = curve is null ? null : await LoadAsync(contextId, mapId, pointId, token);

        return new CurveEdit(PointCurveMappers.Response(scope.Settings, updated?.Override), changed);
    }

    // Publishers can work on different maps concurrently, but a policy change must wait for them
    // before comparing the previous settings and clearing overrides.
    private static Task LockPointForUpdateAsync(
        ServerDbContext db, GuildId guildId, PointId pointId, CancellationToken token)
    {
        const string sql = $$"""
                             SELECT 1 FROM "{{nameof(ServerDbContext.Points)}}"
                             WHERE "{{nameof(Point.Id)}}" = {0} AND "{{nameof(Point.GuildId)}}" = {1}
                             FOR NO KEY UPDATE
                             """;

        return db.Database.ExecuteSqlAsync(FormattableStringFactory.Create(sql, pointId.Value, guildId.Value), token);
    }

    public async Task<Result<PointCurveResponses.Preview, PointCurveError>> PreviewAsync(
        ContextId contextId, RankedMapId mapId, PointId pointId,
        PointCurveRequests.Preview request, CancellationToken token)
    {
        var scope = await LoadAsync(contextId, mapId, pointId, token);

        if (scope is null)
            return Failure<PointCurveResponses.Preview, PointCurveError>(new PointCurveError.NotFound());

        if (request.Accuracies is { Length: > MaxPreviewAccuracies })
            return Failure<PointCurveResponses.Preview, PointCurveError>(
                new PointCurveError.Validation("accuracies",
                    $"At most {MaxPreviewAccuracies} accuracies are allowed."));

        if (request.Points is { Length: < 2 or > AccuracyCurveMath.MaximumPoints })
            return Failure<PointCurveResponses.Preview, PointCurveError>(
                new PointCurveError.Validation("points", "An accuracy curve requires 2..256 samples."));

        var curve = scope.Override?.Curve ?? scope.Settings.Accuracy;

        if (request.Points is not null
            && !AccuracyCurveMath.Validate(Array.ConvertAll(request.Points, x => new CurvePoint(x.X, x.Y)))
                .TryGetValue(out curve, out var error))
            return Failure<PointCurveResponses.Preview, PointCurveError>(
                new PointCurveError.Validation("points", error));

        var basePoints = scope.Settings.Difficulty.ProjectValue(scope.DiffStar);
        var ratio = scope.Settings.AccuracyBonusRatio;
        var values = new List<PointCurveResponses.PreviewValue>();

        foreach (var fraction in request.Accuracies ?? _defaultPreviewAccuracies)
        {
            if (!Accuracy.TryCreate(fraction * 100d).TryGetValue(out var accuracy, out var accuracyError))
                return Failure<PointCurveResponses.Preview, PointCurveError>(
                    new PointCurveError.Validation("accuracies", accuracyError));

            if (!AccuracyCurveMath.Calculate(basePoints, ratio, accuracy, curve)
                    .TryGetValue(out var raw, out var calculationError))
                return Failure<PointCurveResponses.Preview, PointCurveError>(
                    new PointCurveError.Validation("accuracies", calculationError));

            values.Add(new PointCurveResponses.PreviewValue(
                fraction, ratio == 0 ? 0 : AccuracyCurveMath.Evaluate(curve, accuracy), raw));
        }

        return new PointCurveResponses.Preview(
            PointCurveMappers.Response(scope.Settings, scope.Override) with
            {
                Points = PointCurveMappers.Samples(curve)
            },
            basePoints,
            ratio,
            basePoints * ratio,
            [.. values]);
    }

    public ValueTask QueueRefreshAsync(RankedMapId mapId, PointId pointId, CancellationToken token)
        => QueueRefreshAsync([mapId], pointId, token);

    internal ValueTask QueueRefreshAsync(RankedMapId[] mapIds, PointId pointId, CancellationToken token)
    {
        return QueueAsync(async cancellationToken =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<PointCurveService>();
            HashSet<(ContextId ContextId, RankedMapId MapId)>? changed = null;

            try
            {
                changed = await service.RefreshBatchAsync(mapIds, pointId, cancellationToken);

                foreach (var context in changed.GroupBy(x => x.ContextId, x => x.MapId))
                    await scope.ServiceProvider.GetRequiredService<MapPointCurvePipeline>()
                        .ExecuteBatchAsync(context.Key, context.ToArray(), pointId, cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException
                                          && !cancellationToken.IsCancellationRequested
                                          && (mapIds.Length > 1 || changed is not null))
            {
                // A failed publication can roll back all curves. After a successful publication,
                // rerank changed maps even if reading their benchmarks again would show no changes.
                var retryMaps = changed?
                    .Select(x => x.MapId)
                    .ToArray() ?? mapIds;
                var failures = new List<Exception>();

                scope.ServiceProvider.GetRequiredService<ILogger<PointCurveService>>()
                    .LogWarning(error, "Retrying curve updates individually for {Count} maps", retryMaps.Length);

                foreach (var mapId in retryMaps)
                    try
                    {
                        await using var retry = scopes.CreateAsyncScope();

                        await retry.ServiceProvider.GetRequiredService<MapPointCurvePipeline>()
                            .RetryAsync(mapId, pointId, cancellationToken);
                    }
                    catch (Exception failure) when (failure is not OperationCanceledException
                                                    && !cancellationToken.IsCancellationRequested)
                    {
                        failures.Add(failure);
                    }

                if (failures.Count > 0) throw new AggregateException(failures);
            }
        }, token);
    }

    public ValueTask QueueRecalculationAsync(
        RankedMapId mapId, PointId pointId, bool regenerate, PlayerId? affectedPlayer = null,
        CancellationToken token = default)
        => QueueAsync(async cancellationToken =>
        {
            await using var scope = scopes.CreateAsyncScope();

            await scope.ServiceProvider.GetRequiredService<MapPointCurvePipeline>()
                .ExecuteAsync(mapId, pointId, regenerate, affectedPlayer, token: cancellationToken);
        }, token);

    // Bulk imports already running on this queue must not wait for space in their own queue.
    private ValueTask QueueAsync(Func<CancellationToken, ValueTask> work, CancellationToken token)
        => HeavyQueueProcessingService.IsProcessingWorkItem
            ? work(token)
            : queue.QueueBackgroundWorkItemAsync(work, token);

    internal async Task<bool> RefreshAsync(RankedMapId mapId, PointId pointId, CancellationToken token)
        => (await RefreshBatchAsync([mapId], pointId, token)).Count != 0;

    internal async Task<HashSet<(ContextId ContextId, RankedMapId MapId)>> RefreshBatchAsync(
        RankedMapId[] mapIds, PointId pointId, CancellationToken token)
    {
        // Keep changes across retries in case a connection was lost during commit.
        var changed = new HashSet<(ContextId, RankedMapId)>();

        await db.Database.CreateExecutionStrategy().ExecuteAsync(
            (service: this, db, mapIds, pointId, changed), static async (state, token) =>
            {
                const string lockPoint =
                    $$"""SELECT 1 FROM "{{nameof(ServerDbContext.Points)}}" WHERE "{{nameof(Point.Id)}}" = {0} FOR SHARE""";

                var (service, db, mapIds, pointId, changed) = state;
                await using var transaction = await db.Database.BeginTransactionAsync(token);

                // Keep the benchmark read and publication together across score changes and member removals.
                await RankedScoreUpdateRankPipeline.LockMapsAsync(mapIds, db, token);
                await db.Database.ExecuteSqlAsync(FormattableStringFactory.Create(lockPoint, pointId.Value), token);

                var scopes = await service.Scopes(null, mapIds, pointId).ToArrayAsync(token);

                if (scopes.Length == 0 || scopes[0].Settings is not
                        { MapCurvePolicy: PointCurvePolicy.ScoreDerivedMapCurve, AccuracyBonusRatio: > 0 } settings)
                    return;

                var count = settings.RunnerUpRewardFractions.Length + 1;
                var ids = Array.ConvertAll(scopes, static scope => scope.MapId.Value);
                var benchmarks = await db.Database.SqlQueryRaw<Benchmarks>(_benchmarksSql, ids, pointId.Value, count)
                    .ToDictionaryAsync(x => new RankedMapId(x.MapId), x => x.Accuracies, token);

                foreach (var scope in scopes)
                    if (await service.RefreshLockedAsync(scope, benchmarks[scope.MapId], token))
                        changed.Add((scope.ContextId, scope.MapId));

                await transaction.CommitAsync(token);
            }, token);

        return changed;
    }

    private async Task<bool> RefreshLockedAsync(Scope scope, double[] accuracies, CancellationToken token)
    {
        if (accuracies.Length == 0)
            return scope.Override is not null && await SaveAsync(scope, null, [], token);

        if (scope.Override is not null && accuracies.AsSpan().SequenceEqual(scope.Override.BenchmarkAccuracies))
            return false;

        var generated = NativeCurveGenerator.Generate(
            accuracies, scope.Settings.RunnerUpRewardFractions, SamplingTolerance);

        if (generated.IsFailure) throw new InvalidOperationException(generated.Error);

        return await SaveAsync(scope, generated.Value.Curve, accuracies, token);
    }

    private async Task<bool> SaveAsync(Scope scope, CustomCurve? curve, double[] benchmarks, CancellationToken token)
    {
        if (curve is null)
        {
            var removed = await db.RankedMapPointCurves
                .Where(x => x.RankedMapId == scope.MapId && x.PointId == scope.PointId)
                .ExecuteDeleteAsync(token);

            db.ChangeTracker.Clear();

            return removed > 0;
        }

        var samples = Array.ConvertAll(curve.Points, x => new NpgsqlPoint(x.X, x.Y));
        var updatedAt = clock.GetUtcNow();

        // PostgreSQL point[] has no equality operator, we compare its ordered double coordinates exactly.
        var changed = await db.Database.ExecuteSqlAsync(
            FormattableStringFactory.Create(_saveCurveSql, scope.MapId.Value, scope.PointId.Value,
                samples, benchmarks, updatedAt), token) > 0;

        if (!changed)
            await db.Database.ExecuteSqlAsync(
                FormattableStringFactory.Create(_updateBenchmarksSql, scope.MapId.Value, scope.PointId.Value,
                    samples, benchmarks, updatedAt), token);

        db.ChangeTracker.Clear();

        return changed;
    }

    private Task<Scope?> LoadAsync(
        ContextId? contextId, RankedMapId mapId, PointId pointId, CancellationToken token)
        => Scopes(contextId, [mapId], pointId).SingleOrDefaultAsync(token);

    private IQueryable<Scope> Scopes(ContextId? contextId, RankedMapId[] mapIds, PointId pointId)
        => from map in db.RankedMaps
            where ((IEnumerable<RankedMapId>)mapIds).Contains(map.Id)
                  && (contextId == null || map.ContextId == contextId)
            from point in map.Context.Points
            where point.Id == pointId && point.GuildId == map.GuildId
            from curve in db.RankedMapPointCurves
                .Where(x =>
                    x.RankedMapId == map.Id
                    && x.PointId == point.Id
                    && point.CurveSettings.MapCurvePolicy != PointCurvePolicy.Shared)
                .DefaultIfEmpty()
            select new Scope(point.Id, point.CurveSettings, map.ContextId, map.Id, map.Rating.DiffStar, curve);

    internal static Result<CurveSettings> ValidateSettings(PointCurveRequests.UpdateSettings request)
    {
        if (request.Policy is null
            || request.DifficultyCurve is not { Length: >= 2 and <= AccuracyCurveMath.MaximumPoints })
            return Failure<CurveSettings>("A policy and 2..256 difficulty samples are required.");

        var difficulty = request.DifficultyCurve
            .Select(x => new CurvePoint(x.X, x.Y))
            .ToArray();

        if (difficulty[0].X < difficulty[^1].X) Array.Reverse(difficulty);

        // All guild points use exponential weighting. A reward R can contribute up to R / (1 - multiplier)
        // across a member's passes. Leave one float step for rounding when storing the total as real.
        var maximumPerPass = float.BitDecrement(float.MaxValue) * (1 - WeightingSettings.Default.Multiplier);

        if (difficulty
            .Where((sample, index) =>
                !double.IsFinite(sample.X)
                || sample.X < 0
                || index > 0 && difficulty[index - 1].X <= sample.X
                || !AccuracyCurveMath.MaximumReward(sample.Y, request.AccuracyBonusRatio).TryGetValue(out var reward)
                || reward > maximumPerPass)
            .Any())
            return Failure<CurveSettings>(
                "Difficulty samples must be ordered, finite and yield representable nonnegative rewards and totals.");

        if (request.DefaultAccuracyCurve is not { Length: <= AccuracyCurveMath.MaximumPoints })
            return Failure<CurveSettings>("An accuracy curve requires 2..256 samples.");

        var native = request.Policy as PointCurveRequests.Policy.ScoreDerivedMapCurve;
        var accuracy = request is { AccuracyBonusRatio: 0, DefaultAccuracyCurve: [] }
            ? Success(new CustomCurve([]))
            : AccuracyCurveMath.Validate(
                Array.ConvertAll(request.DefaultAccuracyCurve, x => new CurvePoint(x.X, x.Y)),
                requireMonotone: native is not null);

        if (accuracy.IsFailure)
            return Failure<CurveSettings>(accuracy.Error);

        var fractions = native?.RunnerUpRewardFractions ?? [];
        if (native is not null
            && (native.RunnerUpRewardFractions is not { Length: <= NativeCurveGenerator.MaximumRunnerUps }
                || NativeCurveGenerator.Generate([1], fractions, SamplingTolerance).IsFailure))
            return Failure<CurveSettings>(
                "Runner-up fractions must contain at most ten non-increasing values in [0,1].");

        return new CurveSettings
        {
            Difficulty = new CustomCurve(difficulty),
            Accuracy = accuracy.Value,
            AccuracyBonusRatio = request.AccuracyBonusRatio,
            MapCurvePolicy = request.Policy switch
            {
                PointCurveRequests.Policy.Shared => PointCurvePolicy.Shared,
                PointCurveRequests.Policy.EditableMapCurve => PointCurvePolicy.EditableMapCurve,
                PointCurveRequests.Policy.ScoreDerivedMapCurve => PointCurvePolicy.ScoreDerivedMapCurve
            },
            RunnerUpRewardFractions = (double[])fractions.Clone()
        };
    }

    private sealed record Scope(
        PointId PointId,
        CurveSettings Settings,
        ContextId ContextId,
        RankedMapId MapId,
        DifficultyStar DiffStar,
        RankedMapPointCurve? Override);

    private sealed record CurveEdit(PointCurveResponses.Curve Response, bool Changed);

    private sealed record Benchmarks(long MapId, double[] Accuracies);
}