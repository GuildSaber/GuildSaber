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
    private static readonly string _updateTotalsSql =
        $$"""
          WITH categories AS (
              SELECT NULL::int AS category_id
              UNION ALL
              SELECT "{{nameof(Category.Id)}}" FROM "{{nameof(ServerDbContext.Categories)}}" WHERE "{{nameof(Category.ContextId)}}" = {1}
          ), passes AS (
              SELECT "{{nameof(RankedScore.RankedMapId)}}", "{{nameof(ScoredRankedScore.RawPoints)}}" AS raw_points
              FROM "{{nameof(ServerDbContext.RankedScores)}}"
              WHERE "{{nameof(RankedScore.GuildId)}}" = {0} AND "{{nameof(RankedScore.ContextId)}}" = {1}
                  AND "{{nameof(RankedScore.PlayerId)}}" = {2} AND "{{nameof(RankedScore.PointId)}}" = {3}
                  AND "{{nameof(RankedScore.IsSelected)}}"
                  AND "{{nameof(RankedScore.Type)}}" IN ({{(int)RankedScore.ERankedScoreType.Valid}}, {{(int)RankedScore.ERankedScoreType.Accepted}})
          ), pools AS (
              SELECT NULL::int AS category_id, raw_points FROM passes
              UNION ALL
              SELECT mc."{{nameof(MemberPointStat.CategoryId)}}", p.raw_points
              FROM passes p
              JOIN "{{RankedMapConfiguration.CategoryJoinTableName}}" mc
                  ON mc."{{nameof(RankedScore.ContextId)}}" = {1}
                  AND mc."{{nameof(RankedScore.RankedMapId)}}" = p."{{nameof(RankedScore.RankedMapId)}}"
          ), ranked AS (
              SELECT category_id, raw_points,
                  ROW_NUMBER() OVER (PARTITION BY category_id ORDER BY raw_points DESC) AS position
              FROM pools
          ), totals AS (
              SELECT c.category_id, t.pass_count, t.points
              FROM categories c CROSS JOIN LATERAL (
                  SELECT COUNT(*)::int AS pass_count, SUM(p.raw_points) AS points
                  FROM passes p
                  WHERE c.category_id IS NULL OR EXISTS (
                      SELECT 1 FROM "{{RankedMapConfiguration.CategoryJoinTableName}}" mc
                      WHERE mc."{{nameof(RankedScore.ContextId)}}" = {1}
                          AND mc."{{nameof(RankedScore.RankedMapId)}}" = p."{{nameof(RankedScore.RankedMapId)}}"
                          AND mc."{{nameof(MemberPointStat.CategoryId)}}" = c.category_id
                  )
              ) t WHERE NOT {4}
              UNION ALL
              SELECT category_id, COUNT(*)::int,
                  SUM(raw_points * POWER({5}, position - 1)) FILTER (WHERE position - 1 <= {6})
              FROM ranked WHERE {4}
              GROUP BY category_id
          )
          MERGE INTO "{{nameof(ServerDbContext.MemberPointStats)}}" AS stat
          USING (
              SELECT c.category_id, COALESCE(t.pass_count, 0) AS pass_count, COALESCE(t.points, 0)::real AS points
              FROM categories c
              LEFT JOIN totals t ON t.category_id IS NOT DISTINCT FROM c.category_id
              WHERE EXISTS (
                  SELECT 1 FROM "{{nameof(ServerDbContext.ContextMembers)}}"
                  WHERE "{{nameof(ContextMember.GuildId)}}" = {0} AND "{{nameof(ContextMember.ContextId)}}" = {1}
                      AND "{{nameof(ContextMember.PlayerId)}}" = {2}
              )
          ) AS src
          ON stat."{{nameof(MemberPointStat.GuildId)}}" = {0} AND stat."{{nameof(MemberPointStat.ContextId)}}" = {1}
              AND stat."{{nameof(MemberPointStat.PlayerId)}}" = {2} AND stat."{{nameof(MemberPointStat.PointId)}}" = {3}
              AND stat."{{nameof(MemberPointStat.CategoryId)}}" IS NOT DISTINCT FROM src.category_id
          WHEN MATCHED AND (stat."{{nameof(MemberPointStat.PassCount)}}", stat."{{nameof(MemberPointStat.Points)}}")
              IS DISTINCT FROM (src.pass_count, src.points)
              THEN UPDATE SET "{{nameof(MemberPointStat.PassCount)}}" = src.pass_count, "{{nameof(MemberPointStat.Points)}}" = src.points
          WHEN NOT MATCHED THEN INSERT (
              "{{nameof(MemberPointStat.GuildId)}}", "{{nameof(MemberPointStat.ContextId)}}", "{{nameof(MemberPointStat.PlayerId)}}",
              "{{nameof(MemberPointStat.PointId)}}", "{{nameof(MemberPointStat.CategoryId)}}", "{{nameof(MemberPointStat.PassCount)}}", "{{nameof(MemberPointStat.Points)}}"
          ) VALUES ({0}, {1}, {2}, {3}, src.category_id, src.pass_count, src.points)
          """;

    public async Task ExecuteAsync(PlayerId playerId, Context context, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(context.Points);
        if (context.Points.Count == 0)
            return;

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Calculating member point stats for player {PlayerId} in context {ContextId}",
                playerId, context.Id);

        await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (dbContext, playerId, context), static async (state, token) =>
            {
                await using var transaction = await state.dbContext.Database.BeginTransactionAsync(token);
                await MemberStatsPipeline.LockMemberAsync(
                    state.dbContext, state.context.GuildId, state.context.Id, state.playerId, token);

                foreach (var point in state.context.Points)
                {
                    // Smaller weights cannot affect a float total and POWER can underflow on long leaderboards.
                    var multiplier = point.WeightingSettings.Multiplier;
                    var magnitude = Math.Abs(multiplier);
                    var lastExponent = magnitude is > 0 and < 1
                        ? Math.Log(float.Epsilon) / Math.Log(magnitude)
                        : double.PositiveInfinity;
                    await state.dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(_updateTotalsSql,
                        state.context.GuildId.Value, state.context.Id.Value, state.playerId.Value, point.Id.Value,
                        point.WeightingSettings.IsEnabled, multiplier, lastExponent), token);
                }

                await transaction.CommitAsync(token);
            }, token);

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation(
                "Completed calculating member point stats for player {PlayerId} in context {ContextId}",
                playerId, context.Id);
    }
}