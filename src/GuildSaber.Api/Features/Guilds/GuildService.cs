using System.Drawing;
using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Extensions;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Features.Guilds;

public class GuildService(ServerDbContext dbContext, TimeProvider timeProvider, IOptions<GuildSettings> guildSettings)
{
    public abstract record CreateResponse
    {
        public record Success(Guild Guild) : CreateResponse;
        public record PlayerNotFound : CreateResponse;
        public record ValidationFailure(IEnumerable<KeyValuePair<string, string[]>> Errors) : CreateResponse;
        public record RequirementsFailure(IEnumerable<KeyValuePair<string, string[]>> Errors) : CreateResponse;
        public record TooManyGuildsAsLeader(int CurrentCount, int MaxCount) : CreateResponse;
    }

    public Task<CreateResponse> CreateGuildAsync(
        PlayerId playerId, GuildRequests.CreateGuild request, CancellationToken token = default)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync((service: this, playerId, request),
            static (state, token) => state.service.CreateUnderLockAsync(state.playerId, state.request, token), token);

    private async Task<CreateResponse> CreateUnderLockAsync(
        PlayerId playerId, GuildRequests.CreateGuild request, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(token);
        var result = await LockFounderAsync(playerId, token)
            .ToResult(CreateResponse () => new CreateResponse.PlayerNotFound())
            .Check(async _ => await ValidateUserGuildCreationLimit(playerId, token)
                .MapError(CreateResponse (x) => new CreateResponse.TooManyGuildsAsLeader(x.current, x.max)))
            .Check(subInfo => ValidateCreationRequirements(subInfo, guildSettings.Value.Creation)
                .MapError(CreateResponse (errors) => new CreateResponse.RequirementsFailure(errors)))
            .Bind(_ => MakeGuildAndValidate(request.Info, request.Requirements)
                .MapError(CreateResponse (errors) => new CreateResponse.ValidationFailure(errors)));

        if (!result.TryGetValue(out var guild, out var error)) return error;

        await dbContext.AddAndSaveAsync(guild, token);
        var context = new Context
        {
            GuildId = guild.Id,
            Type = Context.EContextType.Default,
            Info = new ContextInfo("General", "The general guild context.")
        };

        dbContext.Contexts.Add(context);

        var now = timeProvider.GetUtcNow();

        dbContext.Members.Add(new Member
        {
            GuildId = guild.Id,
            PlayerId = playerId,
            CreatedAt = now,
            EditedAt = now,
            Permissions = EPermission.GuildLeader,
            JoinState = Member.EJoinState.Joined,
            Priority = await MemberService.GetNextPriority(dbContext, playerId, token)
        });
        await dbContext.SaveChangesAsync(token);

        dbContext.ContextMembers.Add(new ContextMember
        {
            GuildId = guild.Id,
            ContextId = context.Id,
            PlayerId = playerId
        });
        await dbContext.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return new CreateResponse.Success(guild);
    }

    public static Result<(GuildInfo, GuildRequirements, string? DiscordInviteCode),
            List<KeyValuePair<string, string[]>>>
        ValidateGuildCreationRequest(
            GuildResponses.GuildInfo info,
            GuildResponses.GuildRequirements requirements,
            string? discordInviteCode)
    {
        var nameResult = Name_5_50.TryCreate(info.Name);
        var descriptionResult = Description.TryCreate(info.Description);

        List<KeyValuePair<string, string[]>> validationErrors = [.. requirements.GetValidationErrors()];
        if (!nameResult.TryGetValue(out _))
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.GuildInfo.Name), [nameResult.Error]));

        if (!Name_2_6.TryCreate(info.SmallName, "Small name").TryGetValue(out _, out var nameError))
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.GuildInfo.SmallName), [nameError]));

        if (!descriptionResult.TryGetValue(out _, out var descriptionError))
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.GuildInfo.Description), [descriptionError]));

        if (discordInviteCode is { Length: > 32 })
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.GuildDiscordInfo.InviteCode),
                ["Discord invite code must be 32 characters or less."]));

        if (validationErrors.Count > 0)
            return Failure<(GuildInfo, GuildRequirements, string?), List<KeyValuePair<string, string[]>>>(
                validationErrors);

        return (new GuildInfo
        {
            Name = nameResult.Value,
            SmallName = Name_2_6.CreateUnsafe(info.SmallName).Value,
            Description = descriptionResult.Value,
            Color = Color.FromArgb(info.Color),
            CreatedAt = DateTimeOffset.UtcNow
        }, requirements.Map(), discordInviteCode);
    }

    /// <summary>
    /// Validates the guild creation request and constructs a new Guild object
    /// </summary>
    private static Result<Guild, List<KeyValuePair<string, string[]>>> MakeGuildAndValidate(
        GuildResponses.GuildInfo info,
        GuildResponses.GuildRequirements requirements,
        string? discordInviteCode = null)
    {
        var validationResult = ValidateGuildCreationRequest(info, requirements, discordInviteCode);
        if (!validationResult.TryGetValue(out var tuple, out var errors))
            return Failure<Guild, List<KeyValuePair<string, string[]>>>(errors);

        return Success<Guild, List<KeyValuePair<string, string[]>>>(new Guild
        {
            Info = tuple.Item1,
            Requirements = tuple.Item2,
            Status = Guild.EGuildStatus.Unverified,
            // Discord Guild should only be set after by a patch request (by the guild leader or a manager)
            DiscordInfo = new GuildDiscordInfo(null, tuple.DiscordInviteCode, null, null)
        });
    }

    private async Task<Maybe<PlayerSubscriptionInfo>> LockFounderAsync(PlayerId playerId, CancellationToken token)
    {
        // Count led guilds in a separate statement so it sees any creation that committed while we waited.
        const string sql = $$"""
                             SELECT * FROM "{{nameof(ServerDbContext.Players)}}"
                             WHERE "{{nameof(Player.Id)}}" = {0} FOR NO KEY UPDATE
                             """;

        return await dbContext.Players
                .FromSql(FormattableStringFactory.Create(sql, playerId.Value))
                .Select(p => p.SubscriptionInfo)
                .Cast<PlayerSubscriptionInfo?>()
                .FirstOrDefaultAsync(token) switch
            {
                null => None,
                var x => From(x.Value)
            };
    }

    private async Task<UnitResult<(int current, int max)>> ValidateUserGuildCreationLimit(
        PlayerId playerId, CancellationToken token)
        => await GetLedGuildCountAsync(playerId, token) switch
        {
            var count when count >= guildSettings.Value.Creation.MaxGuildCountPerUser
                => Failure((count, guildSettings.Value.Creation.MaxGuildCountPerUser)),
            _ => UnitResult.Success<(int, int)>()
        };

    private Task<int> GetLedGuildCountAsync(PlayerId playerId, CancellationToken token)
        => dbContext.Members
            .Where(MemberService.ActiveMember)
            .CountAsync(x => x.PlayerId == playerId && (x.Permissions & EPermission.GuildLeader) != 0, token);

    /// <summary>
    /// Validates if a player meets guild creation requirements based on their subscription tier
    /// </summary>
    /// <param name="subscriptionInfo">The player's subscription information</param>
    /// <param name="settings">The guild creation settings to check against</param>
    /// <returns>
    /// Success if requirements are met, or Failure with specific validation errors when requirements are not met
    /// </returns>
    /// <remarks>
    /// Currently checks if the player's subscription tier meets the minimum required tier for guild creation
    /// </remarks>
    private static UnitResult<IEnumerable<KeyValuePair<string, string[]>>>
        ValidateCreationRequirements(PlayerSubscriptionInfo subscriptionInfo, GuildCreationSettings settings)
        => subscriptionInfo switch
        {
            { Tier: var tier } when (int)tier < (int)settings.RequiredSubscriptionTier
                => Failure<IEnumerable<KeyValuePair<string, string[]>>>([
                        new KeyValuePair<string, string[]>(
                            "SubscriptionTier",
                            [
                                $"You must have a subscription tier of at least {settings.RequiredSubscriptionTier} to create a guild."
                            ]
                        )
                    ]
                ),
            _ => UnitResult.Success<IEnumerable<KeyValuePair<string, string[]>>>()
        };
}