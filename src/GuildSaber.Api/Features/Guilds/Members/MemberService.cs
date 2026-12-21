using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Players;
using GuildSaber.Api.Features.Players.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatLeader.Models.Responses;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.Players;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Database.Models.Server.Guilds.GuildRequirementsExtensions.GuildRequirement;
using static GuildSaber.Api.Features.Guilds.Members.MemberService.JoinResponse;
using DepartGuild = GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests.DepartGuild;
using EAction = GuildSaber.Database.Models.Server.Guilds.Members.GuildModerationEntry.EAction;
using ModerateMember = GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests.ModerateMember;
using AffectedMap = GuildSaber.Api.Features.Guilds.Members.Pipelines.MemberRemovalPipeline.AffectedMap;

namespace GuildSaber.Api.Features.Guilds.Members;

public sealed class MemberService(
    ServerDbContext dbContext,
    BeatLeaderApi beatLeaderApi,
    TimeProvider timeProvider,
    MemberRemovalPipeline removal,
    IBackgroundTaskQueue taskQueue,
    IServiceScopeFactory serviceScopeFactory)
{
    // Older guild creators have leader permissions but no explicit Joined state.
    public static Expression<Func<Member, bool>> ActiveMember
        => member => member.JoinState == Member.EJoinState.Joined ||
                     member.JoinState == Member.EJoinState.None && (member.Permissions & EPermission.GuildLeader) != 0;

    public closed record JoinResponse
    {
        public sealed record Success(Member Member) : JoinResponse;
        public sealed record Requested(Member Member) : JoinResponse;
        public sealed record AlreadyMember(Member Member) : JoinResponse;
        public sealed record PlayerNotFound : JoinResponse;
        public sealed record GuildNotFound : JoinResponse;
        public sealed record BeatLeaderProfileNotFound(BeatLeaderId BeatLeaderId) : JoinResponse;
        public sealed record BeatLeaderUnavailable : JoinResponse;
        public sealed record RequirementsFailure(IEnumerable<KeyValuePair<string, string[]>> Errors) : JoinResponse;
    }

    public closed record ReviewResponse
    {
        public sealed record Accepted(PlayerId PlayerId) : ReviewResponse;
        public sealed record Refused : ReviewResponse;
        public sealed record NotFound : ReviewResponse;
        public sealed record NotPending : ReviewResponse;
    }

    public closed record RoleChange
    {
        public sealed record Saved : RoleChange;
        public sealed record NotFound : RoleChange;
        public sealed record Conflict : RoleChange;
    }

    public closed record MembershipChangeError
    {
        public sealed record NotFound : MembershipChangeError;
        public sealed record GuildLeader : MembershipChangeError;
        public sealed record Changed : MembershipChangeError;
    }

    private union MembershipChange(ModerateMember, DepartGuild);

    public Task<UnitResult<MembershipChangeError>> ModerateAsync(
        GuildId guildId, PlayerId playerId, PlayerId reviewerId, ModerateMember request, CancellationToken token)
        => ChangeMembershipAsync(guildId, playerId, reviewerId, request, token);

    public Task<UnitResult<MembershipChangeError>> DepartAsync(
        GuildId guildId, PlayerId playerId, DepartGuild request, CancellationToken token)
        => ChangeMembershipAsync(guildId, playerId, playerId, request, token);

    private async Task<UnitResult<MembershipChangeError>> ChangeMembershipAsync(
        GuildId guildId, PlayerId playerId, PlayerId actorId, MembershipChange request, CancellationToken token)
    {
        var result = await InGuildTransactionAsync(guildId,
            token => ChangeMembershipUnderLockAsync(guildId, playerId, actorId, request, token), token);
        if (!result.TryGetValue(out var affected, out var error)) return Failure(error);

        if (request is ModerateMember.Kick or ModerateMember.Ban or DepartGuild.Leave)
            await removal.RefreshAfterRemovalAsync(playerId, affected);
        return UnitResult.Success<MembershipChangeError>();
    }

    private async Task<Result<AffectedMap[], MembershipChangeError>> ChangeMembershipUnderLockAsync(
        GuildId guildId, PlayerId playerId, PlayerId actorId, MembershipChange request, CancellationToken token)
    {
        var target = dbContext.Members.Where(x => x.GuildId == guildId && x.PlayerId == playerId);
        var member = await target.SingleOrDefaultAsync(token);
        if (member is null) return Failure<AffectedMap[], MembershipChangeError>(new MembershipChangeError.NotFound());
        if (member.Permissions.HasFlag(EPermission.GuildLeader))
            return Failure<AffectedMap[], MembershipChangeError>(new MembershipChangeError.GuildLeader());

        bool IsCurrentMember(DateTimeOffset edited)
            => member.JoinState == Member.EJoinState.Joined && member.EditedAt == edited;

        var current = request switch
        {
            DepartGuild.Leave(var edited) => IsCurrentMember(edited),
            ModerateMember.Kick(var edited, _) => IsCurrentMember(edited),
            ModerateMember.Ban(var edited, _) => IsCurrentMember(edited),
            DepartGuild.Withdraw(var edited)
                => member.JoinState == Member.EJoinState.Requested && member.EditedAt == edited,
            ModerateMember.BanApplicant => member.JoinState == Member.EJoinState.Requested,
            ModerateMember.Unban(var edited)
                => member.JoinState == Member.EJoinState.Banned && member.EditedAt == edited
        };
        if (!current) return Failure<AffectedMap[], MembershipChangeError>(new MembershipChangeError.Changed());

        GuildApplication? application = null;
        if (member.JoinState == Member.EJoinState.Requested)
        {
            application = await dbContext.GuildApplications
                .AsTracking()
                .SingleOrDefaultAsync(x => x.GuildId == guildId && x.PlayerId == playerId && x.ReviewedAt == null,
                    token);
            if (application is null || request is ModerateMember.BanApplicant(var id, _) && application.Id != id)
                return Failure<AffectedMap[], MembershipChangeError>(new MembershipChangeError.Changed());
        }

        // A role edit can race this operation without taking the guild lock.
        var now = timeProvider.GetUtcNow();
        var state = request is ModerateMember.Ban or ModerateMember.BanApplicant
            ? Member.EJoinState.Banned
            : Member.EJoinState.None;
        var editedAt = NextEdit(member.EditedAt, now);
        var unchanged = target.Where(x => x.EditedAt == member.EditedAt &&
                                          x.JoinState == member.JoinState && x.Permissions == member.Permissions);
        if (await unchanged.ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Permissions, EPermission.None)
                .SetProperty(x => x.JoinState, state)
                .SetProperty(x => x.EditedAt, editedAt), token) == 0)
            return Failure<AffectedMap[], MembershipChangeError>(new MembershipChangeError.Changed());

        if (request is ModerateMember moderation)
            RecordModeration(member, actorId, moderation, application, now);
        else if (application is not null)
            dbContext.GuildApplications.Remove(application);

        return member.JoinState == Member.EJoinState.Joined
            ? await removal.RemoveRankingsAsync(guildId, playerId, token)
            : Array.Empty<AffectedMap>();
    }

    private void RecordModeration(
        Member member, PlayerId moderatorId, ModerateMember request, GuildApplication? application, DateTimeOffset now)
    {
        var (playerId, guildId) = (member.PlayerId, member.GuildId);
        var (action, notification) = request switch
        {
            ModerateMember.Kick(_, var reason)
                => (EAction.Kick, PlayerNotification.GuildMemberKicked(playerId, guildId, now, CleanReason(reason))),
            ModerateMember.Ban(_, var reason)
                => (EAction.Ban, PlayerNotification.GuildMemberBanned(playerId, guildId, now, CleanReason(reason))),
            ModerateMember.BanApplicant(_, var reason)
                => (EAction.BanApplicant,
                    PlayerNotification.GuildMemberBanned(playerId, guildId, now, CleanReason(reason))),
            ModerateMember.Unban => (EAction.Unban, PlayerNotification.GuildMemberUnbanned(playerId, guildId, now))
        };
        if (application is not null)
        {
            application.ReviewedAt = now;
            application.ReviewedById = moderatorId;
            application.Accepted = false;
            application.RefusalReason = notification.Reason;
        }

        dbContext.PlayerNotifications.Add(notification);
        dbContext.GuildModerationEntries.Add(new GuildModerationEntry
        {
            GuildId = guildId, PlayerId = playerId, ModeratorId = moderatorId,
            Action = action, CreatedAt = now, Reason = notification.Reason
        });
    }

    // PostgreSQL timestamps have microsecond precision. A rejoin must invalidate earlier confirmations.
    private static DateTimeOffset NextEdit(DateTimeOffset previous, DateTimeOffset now)
        => now > previous.AddTicks(10) ? now : previous.AddTicks(10);

    private static string? CleanReason(string? reason) => string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

    private static bool CanRejoin(Member member) => member is { JoinState: Member.EJoinState.Refused }
                                                              or
                                                              {
                                                                  JoinState: Member.EJoinState.None,
                                                                  Permissions: EPermission.None
                                                              };

    public async Task<RoleChange> SetTeamRolesAsync(
        GuildId guildId, PlayerId playerId, EPermission expectedRoles, EPermission roles,
        DateTimeOffset? expectedEditedAt,
        CancellationToken token)
    {
        const EPermission teams = (EPermission)MemberRequests.TeamRoles;
        var member = dbContext.Members.Where(ActiveMember)
            .Where(x => x.GuildId == guildId && x.PlayerId == playerId);
        var now = timeProvider.GetUtcNow();
        var updated = await member.Where(x => (x.Permissions & teams) == expectedRoles &&
                                              (expectedEditedAt == null || x.EditedAt == expectedEditedAt))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Permissions, x => x.Permissions & ~teams | roles & teams)
                .SetProperty(x => x.EditedAt, x => x.EditedAt >= now ? x.EditedAt.AddMilliseconds(1) : now), token);
        if (updated == 0)
            return await member.AnyAsync(token) ? new RoleChange.Conflict() : new RoleChange.NotFound();

        return new RoleChange.Saved();
    }

    private static bool RequiresBeatLeaderProfile(GuildRequirements requirements)
        => requirements
            .Collect()
            .Any(requirement => requirement is not (RequireSubmission or AccountAgeUnix(<= 0)));

    public async Task<JoinResponse> JoinGuildAsync(
        GuildId guildId, PlayerId playerId, string? introduction = null, CancellationToken token = default)
    {
        var existing = await dbContext.Members
            .SingleOrDefaultAsync(x => x.GuildId == guildId && x.PlayerId == playerId, token);
        if (existing is not null && !CanRejoin(existing)) return new AlreadyMember(existing);

        var target = dbContext.Guilds
            .Where(x => x.Id == guildId)
            .Select(x => new { x.Requirements });
        var initial = await target.SingleOrDefaultAsync(token);

        if (initial is null) return new GuildNotFound();

        var player = await dbContext.Players
            .Where(x => x.Id == playerId)
            .Select(x => new { x.LinkedAccounts.BeatLeaderId, x.LinkedAccounts.ScoreSaberId })
            .SingleOrDefaultAsync(token);

        if (player is null or { BeatLeaderId: null, ScoreSaberId: null }) return new PlayerNotFound();

        // Never hold the guild lock while waiting for BeatLeader.
        PlayerResponseFullWithStats? profile = null;

        if (player.BeatLeaderId is { } beatLeaderId && RequiresBeatLeaderProfile(initial.Requirements))
        {
            if (!(await beatLeaderApi.GetPlayerProfileWithStatsAsync(beatLeaderId, token)).TryGetValue(out profile))
                return new BeatLeaderUnavailable();
            if (profile is null) return new BeatLeaderProfileNotFound(beatLeaderId);
        }

        var response = await InGuildTransactionAsync<JoinResponse>(guildId, async token =>
        {
            var guild = await target.SingleOrDefaultAsync(token);

            if (guild is null) return new GuildNotFound();

            var member = await dbContext.Members
                .AsTracking()
                .SingleOrDefaultAsync(x => x.GuildId == guildId && x.PlayerId == playerId, token);

            if (member is not null && !CanRejoin(member)) return new AlreadyMember(member);

            if (RequiresBeatLeaderProfile(guild.Requirements))
            {
                if (player.BeatLeaderId is not { } verifiedId)
                    return new RequirementsFailure([
                        new KeyValuePair<string, string[]>(nameof(BeatLeaderId),
                            ["This guild checks BeatLeader stats. Link a BeatLeader account before joining."])
                    ]);
                if (profile is null)
                    return new RequirementsFailure([
                        new KeyValuePair<string, string[]>(nameof(Guild.Requirements),
                            ["The guild requirements changed. Please try again."])
                    ]);

                var requiresScoreStats = guild.Requirements is { MinPlayCount: > 0 } or { AccountAgeUnix: > 0 };

                if (!profile.TryGetProfileId(verifiedId, out var profileId)
                    || requiresScoreStats && profile.ScoreStats is null)
                    return new BeatLeaderUnavailable();

                if (!await dbContext.LockedPlayer(playerId)
                        .Where(x => x.LinkedAccounts.BeatLeaderId == verifiedId)
                        .OwnsPlatformAsync(profileId.PlatformAccountId, token))
                    return new RequirementsFailure([
                        new KeyValuePair<string, string[]>(nameof(BeatLeaderId),
                            ["We couldn't verify your BeatLeader account. Check your linked accounts and try again."])
                    ]);

                var requirements = GetRequirementsErrorAsFailure(guild.Requirements, profile);

                if (requirements.IsFailure) return new RequirementsFailure(requirements.Error);
            }

            // The edit time in the immediate response must match the value PostgreSQL stores.
            var instant = timeProvider.GetUtcNow();
            var now = instant.AddTicks(-(instant.Ticks % 10));
            var state = guild.Requirements.RequireSubmission ? Member.EJoinState.Requested : Member.EJoinState.Joined;
            if (member is null)
            {
                member = new Member
                {
                    PlayerId = playerId, GuildId = guildId, CreatedAt = now, EditedAt = now,
                    JoinState = state, Permissions = EPermission.None,
                    Priority = await GetNextPriority(dbContext, playerId, token)
                };
                dbContext.Members.Add(member);
            }
            else
            {
                member.JoinState = state;
                member.Permissions = EPermission.None;
                member.EditedAt = NextEdit(member.EditedAt, now);
            }

            if (state == Member.EJoinState.Requested)
            {
                dbContext.GuildApplications.Add(new GuildApplication
                {
                    Id = new GuildApplicationId(Guid.CreateVersion7()), GuildId = guildId, PlayerId = playerId,
                    SubmittedAt = now,
                    Introduction = string.IsNullOrWhiteSpace(introduction) ? null : introduction.Trim()
                });
                return new Requested(member);
            }

            await EnrollAsync(member, token);
            return new Success(member);
        }, token);

        if (response is Success) await RefreshAfterAdmissionAsync(playerId);
        return response;
    }

    public async Task<ReviewResponse> ReviewApplicationAsync(
        GuildId guildId, GuildApplicationId applicationId, PlayerId reviewerId, bool accept, string? reason,
        CancellationToken token)
    {
        var response = await InGuildTransactionAsync<ReviewResponse>(guildId, async token =>
        {
            var application = await dbContext.GuildApplications
                .AsTracking()
                .Include(x => x.Member)
                .SingleOrDefaultAsync(x => x.GuildId == guildId && x.Id == applicationId, token);

            if (application is null) return new ReviewResponse.NotFound();
            if (application.ReviewedAt is not null || application.Member.JoinState != Member.EJoinState.Requested)
                return new ReviewResponse.NotPending();

            var now = timeProvider.GetUtcNow();
            application.ReviewedAt = now;
            application.ReviewedById = reviewerId;
            application.Accepted = accept;
            application.Member.EditedAt = NextEdit(application.Member.EditedAt, now);
            application.Member.Permissions = EPermission.None;
            application.Member.JoinState = accept ? Member.EJoinState.Joined : Member.EJoinState.Refused;
            if (!accept)
            {
                application.RefusalReason = CleanReason(reason);
                dbContext.PlayerNotifications.Add(PlayerNotification.GuildApplicationRefused(
                    application.PlayerId, guildId, now, application.RefusalReason));
                return new ReviewResponse.Refused();
            }

            await EnrollAsync(application.Member, token);
            dbContext.PlayerNotifications.Add(PlayerNotification.GuildApplicationAccepted(
                application.PlayerId, guildId, now));
            return new ReviewResponse.Accepted(application.PlayerId);
        }, token);

        if (response is ReviewResponse.Accepted(var playerId)) await RefreshAfterAdmissionAsync(playerId);
        return response;
    }

    private Task<T> InGuildTransactionAsync<T>(
        GuildId guildId, Func<CancellationToken, Task<T>> change, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync((dbContext, guildId, change),
            static async (state, token) =>
            {
                // Use the same lock as context creation, including when there is no Member row yet.
                const string lockGuild =
                    $$"""SELECT 1 FROM "{{nameof(ServerDbContext.Guilds)}}" WHERE "{{nameof(Guild.Id)}}" = {0} FOR NO KEY UPDATE""";

                var db = state.dbContext;
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(token);
                await db.Database.ExecuteSqlAsync(FormattableStringFactory.Create(lockGuild, state.guildId.Value),
                    token);
                var result = await state.change(token);
                await db.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                return result;
            }, token);

    private async Task EnrollAsync(Member member, CancellationToken token)
    {
        var contexts = await dbContext.Contexts
            .Where(x => x.GuildId == member.GuildId && x.ContextMembers.All(m => m.PlayerId != member.PlayerId))
            .Select(x => x.Id)
            .ToArrayAsync(token);

        foreach (var contextId in contexts)
            dbContext.ContextMembers.Add(new ContextMember
            {
                GuildId = member.GuildId, ContextId = contextId, PlayerId = member.PlayerId
            });
    }

    private ValueTask RefreshAfterAdmissionAsync(PlayerId playerId)
        => taskQueue.QueueBackgroundWorkItemAsync(async token =>
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<PlayerScoresPipeline>()
                .RecalculatePlayerScoresAsync(playerId, token);
        });

    /// <summary>
    /// Validates if a player meets all guild requirements based on their BeatLeader profile
    /// </summary>
    /// <param name="requirements">The guild requirements configuration to check against</param>
    /// <param name="profile">The player's BeatLeader profile with stats</param>
    /// <returns>
    /// Success if all requirements are met, or Failure with specific validation errors when requirements are not met
    /// </returns>
    private UnitResult<IEnumerable<KeyValuePair<string, string[]>>> GetRequirementsErrorAsFailure(
        GuildRequirements requirements, PlayerResponseFullWithStats profile) => requirements
            .Collect()
            .Select<GuildRequirementsExtensions.GuildRequirement, KeyValuePair<string, string[]>?>(req => req switch
            {
                RequireSubmission => null,
                MinRank or MaxRank when profile.Rank <= 0 => new KeyValuePair<string, string[]>(
                    nameof(profile.Rank), ["You need a BeatLeader rank to join this guild."]),
                MinRank when profile.Rank > requirements.MinRank => new KeyValuePair<string, string[]>(
                    nameof(MinRank),
                    [
                        $"Your BeatLeader rank is #{profile.Rank}. You need rank #{requirements.MinRank} or better."
                    ]),
                MaxRank when profile.Rank < requirements.MaxRank => new KeyValuePair<string, string[]>(
                    nameof(MaxRank),
                    [
                        $"Your BeatLeader rank is #{profile.Rank}. This guild accepts players from #{requirements.MaxRank} down."
                    ]),
                MinPP when profile.Pp < requirements.MinPP => new KeyValuePair<string, string[]>(nameof(MinPP),
                    [$"Your PP ({profile.Pp}) is below the minimum required PP ({requirements.MinPP})."]),
                MaxPP when profile.Pp > requirements.MaxPP => new KeyValuePair<string, string[]>(nameof(MaxPP),
                    [$"Your PP ({profile.Pp}) is above the maximum allowed PP ({requirements.MaxPP})."]),
                MinPlayCount(var minimum) when profile.ScoreStats is { TotalPlayCount: var count } && count < minimum
                    => new KeyValuePair<string, string[]>(nameof(MinPlayCount),
                    [
                        $"Your play count ({count}) is below the minimum required play count ({minimum})."
                    ]),
                AccountAgeUnix(> 0 and var seconds) when profile.ScoreStats is { } stats
                    => CheckFirstScore(stats.FirstScoreTime, seconds),
                _ => null
            })
            .Where(x => x is not null)
            .Select(errors => errors!.Value)
            .DistinctBy(error => error.Key)
            .ToArray() switch
        {
            var errors when errors.Length != 0 => Failure<IEnumerable<KeyValuePair<string, string[]>>>(errors),
            _ => UnitResult.Success<IEnumerable<KeyValuePair<string, string[]>>>()
        };

    private KeyValuePair<string, string[]>? CheckFirstScore(int firstScoreTime, int minimumAgeSeconds)
    {
        var cutoff = timeProvider.GetUtcNow().AddSeconds(-minimumAgeSeconds);
        if (firstScoreTime > 0 && firstScoreTime <= cutoff.ToUnixTimeSeconds()) return null;
        return new KeyValuePair<string, string[]>(nameof(AccountAgeUnix),
            [$"Your first BeatLeader score must be on or before {cutoff:yyyy-MM-dd HH:mm:ss} UTC."]);
    }

    /// <summary>
    /// Calculates the next available priority value for a player joining a new guild
    /// </summary>
    /// <param name="dbContext">Database context</param>
    /// <param name="playerId">The unique identifier of the player</param>
    /// <param name="token">Cancels the priority lookup.</param>
    /// <returns>
    /// The next available priority value for the player
    /// </returns>
    /// <remarks>
    /// There is indeed more optimized way to do this, but if it works, and don't cause problem, don't touch it.
    /// </remarks>
    public static async Task<int> GetNextPriority(
        ServerDbContext dbContext, PlayerId playerId, CancellationToken token = default)
        => (await dbContext.Members
                .Where(x => x.PlayerId == playerId)
                .Select(x => x.Priority)
                .ToListAsync(token))
            .Aggregate(1, (current, session) => session > current ? current : current + 1);
}