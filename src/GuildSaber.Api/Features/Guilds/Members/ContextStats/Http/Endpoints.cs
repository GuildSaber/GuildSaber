using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Setup;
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
            .WithPlayerReadQueue()
            .WithName("GetMemberContextStats")
            .WithSummary("Get context stats for a guild member.")
            .WithDescription("Get context statistics for a specific player within a context.");

        group.MapGet("/@me/context-stats", GetCurrentMemberContextStatsAsync)
            .WithPlayerReadQueue()
            .WithName("GetCurrentMemberContextStats")
            .WithSummary("Get context stats for the current authenticated member.")
            .WithDescription("Get context statistics for the current authenticated player within a context.")
            .RequireAuthorization();
    }

    public static Task<Results<Ok<MemberContextStat>, NotFound>> GetCurrentMemberContextStatsAsync(
        ContextId contextId, ServerDbContext dbContext, ContextStatRanks ranks, ClaimsPrincipal claimsPrincipal,
        CancellationToken token)
        => GetMemberContextStatsAsync(contextId, claimsPrincipal.GetPlayerId()!.Value, dbContext, ranks, token);

    public static async Task<Results<Ok<MemberContextStat>, NotFound>> GetMemberContextStatsAsync(
        ContextId contextId, PlayerId playerId, ServerDbContext dbContext, ContextStatRanks ranks,
        CancellationToken token)
    {
        var member = await dbContext.ContextMembers
            .Where(x => x.PlayerId == playerId && x.ContextId == contextId)
            .Select(ContextStatMappers.MapMemberSummaryExpression)
            .SingleOrDefaultAsync(token);

        if (member is null) return TypedResults.NotFound();

        var stats = member.HasPointStats ? await ranks.GetAsync(contextId, playerId, token) : [];

        return TypedResults.Ok(ContextStatMappers.MapMemberContextStat(member, stats));
    }
}