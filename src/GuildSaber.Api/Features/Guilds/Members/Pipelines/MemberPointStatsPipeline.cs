using System.Runtime.CompilerServices;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedScores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Guilds.Members.Pipelines;

public sealed class MemberPointStatsPipeline(ServerDbContext dbContext, ILogger<MemberPointStatsPipeline> logger)
{
    // One row per member, point and category, including zero totals when a pass disappears.
    private static readonly string _updateTotalsSql =
        $$"""
          WITH settings AS (
              SELECT * FROM unnest({3}, {4}, {5}) AS points(point_id, multiplier, last_exponent)
          ), categories AS (
              SELECT NULL::int AS category_id
              UNION ALL
              SELECT "{{nameof(Category.Id)}}" FROM "{{nameof(ServerDbContext.Categories)}}" WHERE "{{nameof(Category.ContextId)}}" = {1}
          ), passes AS (
              SELECT "{{nameof(RankedScore.PlayerId)}}" AS player_id, "{{nameof(RankedScore.PointId)}}" AS point_id,
                  "{{nameof(RankedScore.RankedMapId)}}" AS map_id, "{{nameof(ScoredRankedScore.RawPoints)}}" AS raw_points
              FROM "{{nameof(ServerDbContext.RankedScores)}}"
              WHERE "{{nameof(RankedScore.GuildId)}}" = {0} AND "{{nameof(RankedScore.ContextId)}}" = {1}
                  AND "{{nameof(RankedScore.PlayerId)}}" = ANY({2}) AND "{{nameof(RankedScore.PointId)}}" = ANY({3})
                  AND "{{nameof(RankedScore.IsSelected)}}"
                  AND "{{nameof(RankedScore.Type)}}" IN ({{(int)RankedScore.ERankedScoreType.Valid}}, {{(int)RankedScore.ERankedScoreType.Accepted}})
          ), pools AS (
              SELECT player_id, point_id, NULL::int AS category_id, raw_points FROM passes
              UNION ALL
              SELECT p.player_id, p.point_id, mc."{{nameof(MemberPointStat.CategoryId)}}", p.raw_points
              FROM passes p
              JOIN "{{RankedMapConfiguration.CategoryJoinTableName}}" mc
                  ON mc."{{nameof(RankedScore.ContextId)}}" = {1} AND mc."{{nameof(RankedScore.RankedMapId)}}" = p.map_id
          ), ranked AS (
              SELECT player_id, point_id, category_id, raw_points,
                  ROW_NUMBER() OVER (PARTITION BY player_id, point_id, category_id ORDER BY raw_points DESC) - 1 AS exponent
              FROM pools
          ), totals AS (
              SELECT player_id, point_id, category_id, COUNT(*)::int AS pass_count,
                  -- Preserve real accumulation and keep fractional totals stable across query plans.
                  COALESCE(SUM(raw_points ORDER BY raw_points DESC) FILTER (WHERE multiplier IS NULL),
                      SUM(raw_points * POWER(multiplier, exponent)) FILTER (WHERE exponent <= last_exponent)) AS points
              FROM ranked JOIN settings USING (point_id)
              GROUP BY player_id, point_id, category_id
          ), updated AS (
              MERGE INTO "{{nameof(ServerDbContext.MemberPointStats)}}" AS stat
              USING (
                  SELECT m."{{nameof(ContextMember.PlayerId)}}" AS player_id, p.point_id, c.category_id,
                      COALESCE(t.pass_count, 0) AS pass_count, COALESCE(t.points, 0)::real AS points
                  FROM "{{nameof(ServerDbContext.ContextMembers)}}" m CROSS JOIN settings p CROSS JOIN categories c
                  LEFT JOIN totals t ON t.player_id = m."{{nameof(ContextMember.PlayerId)}}" AND t.point_id = p.point_id
                      AND t.category_id IS NOT DISTINCT FROM c.category_id
                  WHERE m."{{nameof(ContextMember.GuildId)}}" = {0} AND m."{{nameof(ContextMember.ContextId)}}" = {1}
                      AND m."{{nameof(ContextMember.PlayerId)}}" = ANY({2})
              ) AS src
              ON stat."{{nameof(MemberPointStat.GuildId)}}" = {0} AND stat."{{nameof(MemberPointStat.ContextId)}}" = {1}
                  AND stat."{{nameof(MemberPointStat.PlayerId)}}" = src.player_id AND stat."{{nameof(MemberPointStat.PointId)}}" = src.point_id
                  AND stat."{{nameof(MemberPointStat.CategoryId)}}" IS NOT DISTINCT FROM src.category_id
              WHEN MATCHED AND (stat."{{nameof(MemberPointStat.PassCount)}}", stat."{{nameof(MemberPointStat.Points)}}")
                  IS DISTINCT FROM (src.pass_count, src.points)
                  THEN UPDATE SET "{{nameof(MemberPointStat.PassCount)}}" = src.pass_count, "{{nameof(MemberPointStat.Points)}}" = src.points
              WHEN NOT MATCHED THEN INSERT (
                  "{{nameof(MemberPointStat.GuildId)}}", "{{nameof(MemberPointStat.ContextId)}}", "{{nameof(MemberPointStat.PlayerId)}}",
                  "{{nameof(MemberPointStat.PointId)}}", "{{nameof(MemberPointStat.CategoryId)}}", "{{nameof(MemberPointStat.PassCount)}}", "{{nameof(MemberPointStat.Points)}}"
              ) VALUES ({0}, {1}, src.player_id, src.point_id, src.category_id, src.pass_count, src.points)
          )
          -- Standalone point refreshes must also invalidate older snapshots, even on a no-op.
          -- A combined refresh advances the same row once when writing XP.
          UPDATE "{{nameof(ServerDbContext.ContextMembers)}}" m SET "{{nameof(ContextMember.Xp)}}" = m."{{nameof(ContextMember.Xp)}}"
          WHERE {6} AND m."{{nameof(ContextMember.GuildId)}}" = {0} AND m."{{nameof(ContextMember.ContextId)}}" = {1}
              AND m."{{nameof(ContextMember.PlayerId)}}" = ANY({2})
          """;

    public Task ExecuteAsync(PlayerId playerId, Context context, CancellationToken token = default)
        => ExecuteBatchAsync([playerId], MemberStatsContext.From(context), token);

    internal Task ExecuteBatchAsync(PlayerId[] playerIds, MemberStatsContext context, CancellationToken token)
    {
        return context.Points.Count == 0 || playerIds.Length == 0
            ? Task.CompletedTask
            : dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
                (pipeline: this, dbContext, playerIds, context), static async (state, token) =>
                {
                    await using var transaction = await state.dbContext.Database.BeginTransactionAsync(token);
                    var locked = await MemberStatsPipeline.LockMembersAsync(
                        state.dbContext, state.context.GuildId, state.context.Id, state.playerIds, token);

                    if (locked.Length == 0) return;

                    await state.pipeline.RecalculateLockedAsync(locked, state.context, true, token);
                    await transaction.CommitAsync(token);
                }, token);
    }

    internal Task RecalculateLockedAsync(
        PlayerId[] playerIds, MemberStatsContext context, bool advanceMemberVersion, CancellationToken token)
    {
        if (context.Points.Count == 0) return Task.CompletedTask;

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Calculating points for {MemberCount} members in context {ContextId}",
                playerIds.Length, context.Id);

        var pointIds = new int[context.Points.Count];
        var multipliers = new double?[pointIds.Length];
        var lastExponents = new double[pointIds.Length];

        for (var i = 0; i < pointIds.Length; i++)
        {
            var point = context.Points[i];
            var settings = point.WeightingSettings;

            pointIds[i] = point.Id.Value;
            if (!settings.IsEnabled)
                continue;

            // Smaller weights cannot affect a float total and POWER can underflow on long leaderboards.
            var magnitude = Math.Abs(settings.Multiplier);

            multipliers[i] = settings.Multiplier;
            lastExponents[i] = magnitude is > 0 and < 1
                ? Math.Log(float.Epsilon) / Math.Log(magnitude)
                : double.PositiveInfinity;
        }

        var update = FormattableStringFactory.Create(_updateTotalsSql, context.GuildId.Value, context.Id.Value,
            Array.ConvertAll(playerIds, static id => id.Value), pointIds, multipliers, lastExponents,
            advanceMemberVersion);

        return dbContext.Database.ExecuteSqlAsync(update, token);
    }
}