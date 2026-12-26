using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Shared;
using GuildSaber.Api.Transformers;
using GuildSaber.Database.Contexts.Server;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Guilds.Members.MemberService;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberResponses;
using ServerMember = GuildSaber.Database.Models.Server.Guilds.Members.Member;
using IResult = Microsoft.AspNetCore.Http.IResult;

namespace GuildSaber.Api.Features.Guilds.Members.Http;

public class MemberEndpoints : IEndpoints
{
    public const string GetMemberName = "GetMember";

    public static void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var guild = endpoints.MapGroup("guilds/{guildId}")
            .WithTag("Guilds.Members", description: "Endpoints for managing guild members by guild id.");

        guild.MapGet("/bans", GetGuildBansAsync)
            .WithName("GetGuildBans")
            .WithSummary("List guild bans for a guild leader.")
            .WithNoStore()
            .RequireGuildPermission(EPermission.GuildLeader, allowManager: false);

        guild.MapGet("/moderation-history", GetModerationHistoryAsync)
            .WithName("GetModerationHistory")
            .WithSummary("List guild moderation actions for a guild leader.")
            .WithDescription(
                "Search by player or moderator. Entries include optional reasons and default to newest first.")
            .WithNoStore()
            .RequireGuildPermission(EPermission.GuildLeader, allowManager: false);

        var group = guild.MapGroup("/members");
        group.MapGet("/", GetMembersAsync)
            .WithName("GetMembers")
            .WithSummary("List active guild members.")
            .WithDescription("Search by player name or #ID. Pending and inactive memberships are excluded.");

        group.MapPost("/", JoinGuildAtMeAsync)
            .WithName("JoinGuildAtMe")
            .WithExpensiveRequestLimit()
            .WithSummary("Join a guild as the current player.")
            .WithDescription("Join a guild as the current player using their player id from claims.")
            .Produces<Member>()
            .Produces<Member>(StatusCodes.Status202Accepted)
            .Produces<Member>(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesValidationProblem()
            .RequireAuthorization();

        group.MapPost("/departure", DepartGuildAtMeAsync)
            .WithName("DepartGuildAtMe")
            .WithSummary("Leave this guild or withdraw your pending application.")
            .WithDescription("Leaving clears your guild roles, rankings and achievement card choices. " +
                             "Withdrawing deletes the pending application and introduction. Guild leaders cannot leave. "
                             +
                             "Returns 409 if the membership changed.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithNoStore()
            .RequireAuthorization();

        var withPlayerGroup = group.MapGroup("/{playerId}")
            .WithSummary("Endpoints for managing a specific guild member.")
            .WithDescription("Endpoints for managing a specific guild member by player id.");

        withPlayerGroup.MapGet("/", GetMemberAsync)
            .WithName(GetMemberName)
            .WithSummary("Get a member of a guild")
            .WithDescription("Get a current guild member or the viewer's own membership status.")
            .WithOptionalAuthentication();

        withPlayerGroup.MapPut("/roles", SetMemberRolesAsync)
            .WithName("SetMemberRoles")
            .WithSummary("Set an active member's GuildSaber team roles.")
            .WithDescription("Preserves guild leadership. Returns 409 if the team roles or membership edit time "
                             + "differ from the values shown when editing started.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireGuildPermission(EPermission.GuildLeader);

        withPlayerGroup.MapPost("/moderation", ModerateMemberAsync)
            .WithName("ModerateMember")
            .WithSummary("Kick a member, ban a member or applicant, or lift a ban.")
            .WithDescription("Only guild leaders can moderate. Provide the current membership timestamp or pending " +
                             "application ID. Removal clears guild roles, rankings and achievement card preferences. " +
                             "Kicked and unbanned players can join or apply again.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesValidationProblem()
            .WithNoStore()
            .RequireGuildPermission(EPermission.GuildLeader, allowManager: false);

        withPlayerGroup.MapPost("/", JoinGuildAsync)
            .WithName("JoinGuild")
            .WithExpensiveRequestLimit()
            .WithSummary("Join a guild")
            .WithDescription("Join a guild by player id.")
            .Produces<Member>()
            .Produces<Member>(StatusCodes.Status202Accepted)
            .Produces<Member>(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesValidationProblem()
            .RequireManager();

        var applications = endpoints.MapGroup("guilds/{guildId}/applications")
            .WithTag("Guilds.Applications", description: "Review pending guild applications.");
        const EPermission reviewers = EPermission.MemberTeam | EPermission.GuildLeader;

        applications.MapGet("/", GetGuildApplicationsAsync)
            .WithName("GetGuildApplications")
            .WithSummary("List pending applications, oldest first.")
            .WithNoStore()
            .RequireAnyGuildPermission(reviewers);

        applications.MapPost("/{applicationId}/review", ReviewGuildApplicationAsync)
            .WithName("ReviewGuildApplication")
            .WithExpensiveRequestLimit()
            .WithSummary("Accept or refuse a pending application.")
            .WithDescription("The applicant receives a notification including the optional refusal reason.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithNoStore()
            .RequireAnyGuildPermission(reviewers);
    }

    private static async Task<Ok<PagedList<GuildApplication>>> GetGuildApplicationsAsync(
        GuildId guildId, ServerDbContext dbContext,
        [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 10, CancellationToken token = default)
        => TypedResults.Ok(await dbContext.GuildApplications
            .Where(x => x.GuildId == guildId && x.ReviewedAt == null &&
                        x.Member.JoinState == ServerMember.EJoinState.Requested)
            .OrderBy(x => x.SubmittedAt).ThenBy(x => x.Id)
            .Select(MemberMappers.MapApplicationExpression)
            .ToPagedListAsync(page, pageSize, token));

    private static async Task<Results<NoContent, NotFound, ValidationProblem, ProblemHttpResult>>
        ReviewGuildApplicationAsync(
            GuildId guildId, GuildApplicationId applicationId, MemberRequests.ReviewGuildApplication request,
            ClaimsPrincipal principal, MemberService memberService, CancellationToken token)
    {
        if (request.Accept && !string.IsNullOrWhiteSpace(request.Reason))
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(request.Reason)] = ["A reason can only be provided when refusing an application."]
            });

        return await memberService.ReviewApplicationAsync(
                guildId, applicationId, principal.GetPlayerId()!.Value, request.Accept, request.Reason, token) switch
            {
                ReviewResponse.Accepted or ReviewResponse.Refused => TypedResults.NoContent(),
                ReviewResponse.NotFound => TypedResults.NotFound(),
                ReviewResponse.NotPending => TypedResults.Problem(
                    detail: "This application is no longer pending.", statusCode: StatusCodes.Status409Conflict)
            };
    }

    private static async Task<Results<Ok<Member>, NotFound>> GetMemberAsync(
        GuildId guildId, PlayerId playerId, ClaimsPrincipal principal, ServerDbContext dbContext,
        CancellationToken token)
    {
        var viewer = principal.GetPlayerId();
        return await dbContext.Members.Where(x => x.GuildId == guildId && x.PlayerId == playerId)
                .Where(x => x.PlayerId == viewer || ActiveMember.Invoke(x))
                .Select(MemberMappers.MapMemberExpression)
                .FirstOrDefaultAsync(token) switch
            {
                { } member => TypedResults.Ok(member),
                null => TypedResults.NotFound()
            };
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem, ProblemHttpResult>> SetMemberRolesAsync(
        GuildId guildId, PlayerId playerId, MemberRequests.SetMemberRoles request, MemberService service,
        CancellationToken token)
    {
        if (((request.ExpectedRoles | request.Roles) & ~MemberRequests.TeamRoles) != 0)
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(request.Roles)] = ["Only Ranking Team, Scoring Team and Member Team can be assigned."]
            });

        return await service.SetTeamRolesAsync(guildId, playerId, (EPermission)request.ExpectedRoles,
                (EPermission)request.Roles, request.ExpectedEditedAt, token) switch
            {
                RoleChange.Saved => TypedResults.NoContent(),
                RoleChange.NotFound => TypedResults.NotFound(),
                RoleChange.Conflict => TypedResults.Problem(
                    detail: "This membership changed. Review the current roles before saving again.",
                    statusCode: StatusCodes.Status409Conflict)
            };
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> DepartGuildAtMeAsync(
        GuildId guildId, MemberRequests.DepartGuild request, ClaimsPrincipal principal,
        MemberService service, CancellationToken token)
        => MembershipChangeResponse(await service.DepartAsync(guildId, principal.GetPlayerId()!.Value, request, token));

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> ModerateMemberAsync(
        GuildId guildId, PlayerId playerId, MemberRequests.ModerateMember request, ClaimsPrincipal principal,
        MemberService service, CancellationToken token)
        => MembershipChangeResponse(await service.ModerateAsync(guildId, playerId, principal.GetPlayerId()!.Value,
            request, token));

    private static Results<NoContent, NotFound, ProblemHttpResult> MembershipChangeResponse(
        UnitResult<MembershipChangeError> result)
    {
        if (!result.TryGetError(out var error)) return TypedResults.NoContent();
        return error switch
        {
            MembershipChangeError.NotFound => TypedResults.NotFound(),
            MembershipChangeError.GuildLeader => TypedResults.Problem(
                detail: "Guild leaders cannot leave or be removed.", statusCode: StatusCodes.Status409Conflict),
            MembershipChangeError.Changed => TypedResults.Problem(
                detail: "This membership or application has changed. Refresh the list and try again.",
                statusCode: StatusCodes.Status409Conflict)
        };
    }

    private static async Task<Ok<PagedList<ModerationEntry>>> GetModerationHistoryAsync(
        GuildId guildId, [AsParameters] MemberRequests.HistoryFilters filters, ServerDbContext dbContext,
        [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 10,
        MemberRequests.EHistorySorters sortBy = MemberRequests.EHistorySorters.CreatedAt,
        EOrder order = EOrder.Desc, CancellationToken token = default)
    {
        var entries = dbContext.GuildModerationEntries.Where(x => x.GuildId == guildId);
        if (filters.Search?.Trim() is { Length: > 0 } search)
        {
            if (search.StartsWith('#') && PlayerId.TryParse(search[1..], out var playerId))
            {
                entries = entries.Where(x => x.PlayerId == playerId || x.ModeratorId == playerId);
            }
            else
            {
                var pattern = NamePattern(search);
                entries = entries.Where(x => EF.Functions.ILike(x.Player.Info.Username, pattern, "!") ||
                                             EF.Functions.ILike(x.Moderator.Info.Username, pattern, "!"));
            }
        }

        var sorted = sortBy switch
        {
            MemberRequests.EHistorySorters.CreatedAt => entries.OrderBy(order, x => x.CreatedAt),
            MemberRequests.EHistorySorters.PlayerName => entries.OrderBy(order, x => x.Player.Info.Username),
            MemberRequests.EHistorySorters.ModeratorName => entries.OrderBy(order, x => x.Moderator.Info.Username),
            _ => throw new ArgumentOutOfRangeException(nameof(sortBy), sortBy, null)
        };
        return TypedResults.Ok(await sorted.ThenBy(order, x => x.Id)
            .Select(MemberMappers.MapModerationEntryExpression)
            .ToPagedListAsync(page, pageSize, token));
    }

    private static string NamePattern(string search)
        => "%" + search.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";

    private static Task<Ok<PagedList<Member>>> GetGuildBansAsync(
        GuildId guildId, [AsParameters] MemberRequests.BanFilters filters, ServerDbContext dbContext,
        [Range(1, int.MaxValue)] int page = 1, [Range(1, 100)] int pageSize = 10,
        MemberRequests.EMemberSorters sortBy = MemberRequests.EMemberSorters.EditedAt,
        EOrder order = EOrder.Desc, CancellationToken token = default)
        => GetMemberPageAsync(dbContext.Members.Where(x => x.GuildId == guildId &&
                                                           x.JoinState == ServerMember.EJoinState.Banned),
            filters.Search, page, pageSize, sortBy, order, token);

    private static Task<Ok<PagedList<Member>>> GetMembersAsync(
        GuildId guildId, [AsParameters] MemberRequests.Filters filters, ServerDbContext dbContext,
        [Range(1, int.MaxValue)] int page = 1,
        [Range(1, 100)] int pageSize = 10,
        MemberRequests.EMemberSorters sortBy = MemberRequests.EMemberSorters.CreatedAt,
        EOrder order = EOrder.Desc, CancellationToken token = default)
    {
        var members = dbContext.Members.Where(x => x.GuildId == guildId).Where(ActiveMember);
        if (filters.StaffOnly)
            members = members.Where(x => x.Permissions != EPermission.None);
        return GetMemberPageAsync(members, filters.Search, page, pageSize, sortBy, order, token);
    }

    private static async Task<Ok<PagedList<Member>>> GetMemberPageAsync(
        IQueryable<ServerMember> members, string? query, int page, int pageSize,
        MemberRequests.EMemberSorters sortBy, EOrder order, CancellationToken token)
    {
        if (query?.Trim() is { Length: > 0 } search)
        {
            if (search.StartsWith('#') && PlayerId.TryParse(search[1..], out var playerId))
            {
                members = members.Where(x => x.PlayerId == playerId);
            }
            else
            {
                var pattern = NamePattern(search);
                members = members.Where(x => EF.Functions.ILike(x.Player.Info.Username, pattern, "!"));
            }
        }

        return TypedResults.Ok(await members
            .ApplySortOrder(sortBy, order)
            .Select(MemberMappers.MapMemberExpression)
            .ToPagedListAsync(page, pageSize, token));
    }

    /// <inheritdoc cref="JoinGuildAsync" />
    /// <remarks>
    /// Uses the player ID from the current authenticated user's claims.
    /// Returns 401 Unauthorized if no valid player ID is found in the claims.
    /// </remarks>
    private static async Task<IResult> JoinGuildAtMeAsync(
        GuildId guildId, [FromBody] MemberRequests.JoinGuild? request, MemberService memberService,
        LinkGenerator linkGenerator, HttpContext httpContext, CancellationToken token)
        => await JoinGuildAsync(guildId, httpContext.User.GetPlayerId()!.Value, request, memberService,
            linkGenerator, httpContext, token);

    /// <inheritdoc cref="MemberService.JoinGuildAsync" />
    /// <remarks>
    /// This endpoint:
    /// <list type="bullet">
    ///     <item>Returns 200 OK with member details when player joins successfully.</item>
    ///     <item>Returns 202 Accepted with member details when join request is submitted for approval.</item>
    ///     <item>Returns 409 Conflict with member details when player is already a member.</item>
    ///     <item>Returns 400 Bad Request with validation details when requirements aren't met.</item>
    ///     <item>Returns 404 Not Found with problem details when guild, player or BeatLeader profile is not found.</item>
    ///     <item>Returns 503 Service Unavailable when BeatLeader cannot be reached.</item>
    /// </list>
    /// </remarks>
    private static async Task<IResult> JoinGuildAsync(
        GuildId guildId, PlayerId playerId, [FromBody] MemberRequests.JoinGuild? request,
        MemberService memberService, LinkGenerator linkGenerator, HttpContext httpContext, CancellationToken token)
        => await memberService.JoinGuildAsync(guildId, playerId, request?.Introduction, token) switch
        {
            JoinResponse.Success(var member) => TypedResults
                .Ok(member.Map()),
            JoinResponse.Requested(var member) => TypedResults
                .Accepted(linkGenerator.GetUriByName(httpContext, GetMemberName, new { guildId, playerId }),
                    member.Map()),
            JoinResponse.AlreadyMember(var member) => TypedResults
                .Conflict(member.Map()),
            JoinResponse.GuildNotFound => TypedResults.Problem(
                $"Guild with ID {guildId} not found.",
                statusCode: StatusCodes.Status404NotFound),
            JoinResponse.PlayerNotFound => TypedResults.Problem(
                $"Player with ID {playerId} not found.",
                statusCode: StatusCodes.Status404NotFound),
            JoinResponse.BeatLeaderUnavailable => TypedResults.Problem(
                "Couldn't check your BeatLeader profile. Please try again later.",
                statusCode: StatusCodes.Status503ServiceUnavailable),
            JoinResponse.BeatLeaderProfileNotFound(var blId) => TypedResults.Problem(
                $"BeatLeader profile with ID {blId} not found.",
                statusCode: StatusCodes.Status404NotFound),
            JoinResponse.RequirementsFailure(var errors) => TypedResults.ValidationProblem(
                errors: errors,
                detail: "Failed to meet one or more join requirements.")
        };
}

public static class MemberExtensions
{
    public static IQueryable<ServerMember> ApplySortOrder(
        this IQueryable<ServerMember> query, MemberRequests.EMemberSorters sortBy, EOrder order) => sortBy switch
    {
        MemberRequests.EMemberSorters.PlayerId => query.OrderBy(order, x => x.PlayerId),
        MemberRequests.EMemberSorters.PlayerName => query.OrderBy(order, x => x.Player.Info.Username)
            .ThenBy(order, x => x.PlayerId),
        MemberRequests.EMemberSorters.CreatedAt => query.OrderBy(order, x => x.CreatedAt)
            .ThenBy(order, x => x.PlayerId),
        MemberRequests.EMemberSorters.JoinState => query.OrderBy(order, x => x.JoinState)
            .ThenBy(order, x => x.PlayerId),
        MemberRequests.EMemberSorters.EditedAt => query.OrderBy(order, x => x.EditedAt)
            .ThenBy(order, x => x.PlayerId),
        MemberRequests.EMemberSorters.Permissions => query.OrderBy(order, x => x.Permissions)
            .ThenBy(order, x => x.EditedAt)
            .ThenBy(order, x => x.PlayerId),
        _ => throw new ArgumentOutOfRangeException(nameof(sortBy), sortBy, null)
    };
}