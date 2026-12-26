using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Guilds.Members.ContextStats.Http.ContextStatResponses;

namespace GuildSaber.Api.Features.Guilds.Members.ContextStats.Http;

public class ContextStatEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/contexts/{contextId}/members")
            .WithTag("Context.Members.ContextStats",
                description: "Endpoints for accessing context member statistics");

        group.MapGet("/{playerId}/context-stats", GetMemberContextStatsAsync)
            .WithName("GetMemberContextStats")
            .WithSummary("Get context stats for a guild member.")
            .WithDescription("Get context statistics for a specific player within a context.");

        group.MapGet("/@me/context-stats", GetCurrentMemberContextStatsAsync)
            .WithName("GetCurrentMemberContextStats")
            .WithSummary("Get context stats for the current authenticated member.")
            .WithDescription("Get context statistics for the current authenticated player within a context.")
            .RequireAuthorization();
    }

    public static Task<Results<Ok<MemberContextStat>, NotFound>> GetCurrentMemberContextStatsAsync(
        ContextId contextId, ServerDbContext dbContext, ClaimsPrincipal claimsPrincipal, CancellationToken token)
        => GetMemberContextStatsAsync(contextId, claimsPrincipal.GetPlayerId()!.Value, dbContext, token);

    public static async Task<Results<Ok<MemberContextStat>, NotFound>> GetMemberContextStatsAsync(
        ContextId contextId, PlayerId playerId, ServerDbContext dbContext, CancellationToken token)
    {
        var member = await dbContext.ContextMembers
            .Where(x => x.PlayerId == playerId && x.ContextId == contextId)
            .Select(ContextStatMappers.MapMemberSummaryExpression)
            .SingleOrDefaultAsync(token);

        if (member is null) return TypedResults.NotFound();

        var contextStats = dbContext.MemberPointStats.Where(x => x.ContextId == contextId);
        var memberStats = contextStats.Where(x => x.PlayerId == playerId);

        return TypedResults.Ok(new MemberContextStat
        {
            ContextXp = member.Xp,
            CategoryXp = member.Categories,
            PassCountsWithRank = member.ReferencePointId is { } pointId
                ? await memberStats
                    .Where(x => x.PointId == pointId)
                    .OrderBy(x => x.CategoryId != null)
                    .ThenBy(x => x.CategoryId)
                    .Select(ContextStatMappers.MapPassCountWithRankExpression(contextStats))
                    .ToArrayAsync(token)
                : [],
            SimplePointsWithRank = await memberStats
                .OrderBy(x => x.PointId)
                .ThenBy(x => x.CategoryId != null)
                .ThenBy(x => x.CategoryId)
                .Select(ContextStatMappers.MapSimplePointWithRankExpression(contextStats))
                .ToArrayAsync(token)
        });
    }
}