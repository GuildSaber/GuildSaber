using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.RankedScores.Http;
using GuildSaber.Api.Shared;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.RankedScores;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http.ScoreVerdictRequests;
using static GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http.ScoreVerdictResponses;

namespace GuildSaber.Api.Features.Guilds.ScoreVerdicts.Http;

public sealed class ScoreVerdictEndpoints : IEndpoints
{
    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/contexts/{contextId}/score-reviews", GetReviewsAsync)
            .WithTags("Guild.ScoreVerdicts")
            .WithName("GetContextScoreReviews")
            .WithSummary("List plays to review or already reviewed in this context.")
            .WithDescription(
                "Returns each play once across point types and ranked maps. Reviewed plays show the current guild verdict immediately.")
            .RequireGuildPermission(EPermission.ScoringTeam);

        var group = endpoints.MapGroup("/guilds/{guildId}/scores/{scoreId}/verdict")
            .WithTag("Guild.ScoreVerdicts", description: "Scoring team decisions shared by the guild's contexts.");

        group.MapGet("", GetAsync)
            .WithName("GetGuildScoreVerdict")
            .WithSummary("Get the guild's decision for a score.")
            .RequireGuildPermission(EPermission.ScoringTeam);

        group.MapPut("", SetAsync)
            .WithName("SetGuildScoreVerdict")
            .WithSummary("Create or replace the guild's decision for a score.")
            .WithDescription(
                "Changes queue recalculation across the guild. Send If-None-Match: * to decide an unreviewed score only.")
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesValidationProblem()
            .RequireGuildPermission(EPermission.ScoringTeam);

        group.MapDelete("", RemoveAsync)
            .WithName("DeleteGuildScoreVerdict")
            .WithSummary("Reopen a score for review throughout the guild.")
            .WithDescription("Removes the verdict and queues recalculation under each ranked map's requirements.")
            .RequireGuildPermission(EPermission.ScoringTeam);
    }

    /// <param name="contextId">The context whose ranked maps are under review.</param>
    /// <param name="dbContext">The server database.</param>
    /// <param name="principal">The viewer used to resolve achievement visibility.</param>
    /// <param name="status">Pending plays are shown oldest first. Reviewed plays are shown by the latest guild decision.</param>
    /// <param name="scoreId">Limit the review list to one underlying play.</param>
    /// <param name="page">The one-based page number.</param>
    /// <param name="pageSize">The number of plays per page.</param>
    /// <param name="token">The request cancellation token.</param>
    private static async Task<Ok<PagedList<ScoreReview>>> GetReviewsAsync(
        [FromRoute] ContextId contextId,
        ServerDbContext dbContext,
        ClaimsPrincipal principal,
        [EnumDataType(typeof(ReviewStatus))] ReviewStatus status = ReviewStatus.Pending,
        ScoreId? scoreId = null,
        [Range(1, int.MaxValue)] int page = 1,
        [Range(1, 100)] int pageSize = 10,
        CancellationToken token = default)
    {
        var candidates = dbContext.RankedScores.Where(x => x.ContextId == contextId);
        if (scoreId.HasValue)
            candidates = candidates.Where(x => x.ScoreId == scoreId);
        if (status == ReviewStatus.Pending)
            candidates = candidates.Where(x => x.RankedMap.Requirements.NeedConfirmation && !(x is InvalidRankedScore));

        var representativeIds = candidates
            .GroupBy(x => x.ScoreId)
            .Select(group => group.Min(x => x.Id));
        var reviews = dbContext.RankedScores
            .AsSplitQuery()
            .AsExpandable()
            .Where(x => representativeIds.Contains(x.Id))
            .LeftJoin(dbContext.GuildScoreVerdicts,
                ranked => new { ranked.GuildId, ranked.ScoreId },
                verdict => new { verdict.GuildId, verdict.ScoreId },
                (ranked, verdict) => new { Ranked = ranked, Verdict = verdict });

        var ordered = status == ReviewStatus.Pending
            ? reviews
                .Where(x => x.Verdict == null)
                .OrderBy(x => x.Ranked.Score.SetAt)
            : reviews
                .Where(x => x.Verdict != null)
                .OrderByDescending(x => x.Verdict!.DecidedAt);
        var mapEntry = RankedScoreMappers.MapRankedScoreWithRankedMapExpression(
            AchievementMappers.VisibleTo(dbContext, principal.GetPlayerId()));

        return TypedResults.Ok(await ordered
            .ThenBy(x => x.Ranked.ScoreId)
            .Select(x => new ScoreReview(
                mapEntry.Invoke(x.Ranked),
                x.Verdict == null ? null : ScoreVerdictMappers.MapScoreVerdictExpression.Invoke(x.Verdict)))
            .ToPagedListAsync(page, pageSize, token));
    }

    private static async Task<Results<Ok<ScoreVerdict>, NotFound>> GetAsync(
        [FromRoute] GuildId guildId,
        [FromRoute] ScoreId scoreId,
        ServerDbContext dbContext,
        CancellationToken token)
        => await dbContext.GuildScoreVerdicts
            .Where(x => x.GuildId == guildId && x.ScoreId == scoreId)
            .Select(ScoreVerdictMappers.MapScoreVerdictExpression)
            .SingleOrDefaultAsync(token) is { } verdict
            ? TypedResults.Ok(verdict)
            : TypedResults.NotFound();

    private static async Task<Results<CreatedAtRoute, NoContent, NotFound, ProblemHttpResult>> SetAsync(
        [FromRoute] GuildId guildId,
        [FromRoute] ScoreId scoreId,
        [FromBody] SetScoreVerdict request,
        [FromHeader(Name = "If-None-Match")] string? ifNoneMatch,
        ScoreVerdictService service,
        CancellationToken token)
    {
        if (ifNoneMatch is not (null or "*"))
            return TypedResults.Problem("Only If-None-Match: * is supported.",
                statusCode: StatusCodes.Status400BadRequest);

        var result = await service.SetAsync(guildId, scoreId, request.Decision, ifNoneMatch is "*", token);
        if (result.IsFailure)
            return result.Error == ScoreVerdictService.WriteError.VerdictAlreadyExists
                ? TypedResults.Problem("This score already has a guild verdict.",
                    statusCode: StatusCodes.Status412PreconditionFailed)
                : TypedResults.NotFound();

        return result.Value == ScoreVerdictService.WriteOutcome.Created
            ? TypedResults.CreatedAtRoute("GetGuildScoreVerdict", new { guildId, scoreId })
            : TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, NotFound>> RemoveAsync(
        [FromRoute] GuildId guildId,
        [FromRoute] ScoreId scoreId,
        ScoreVerdictService service,
        CancellationToken token)
        => await service.RemoveAsync(guildId, scoreId, token)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
}