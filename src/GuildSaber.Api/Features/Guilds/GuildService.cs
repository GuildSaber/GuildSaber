using System.Data;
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
using Microsoft.AspNetCore.JsonPatch.SystemTextJson;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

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

    public readonly record struct PatchPermissions(bool CanChangeStatus, bool CanTransferDiscordServer);

    public closed record PatchError
    {
        public sealed record NotFound : PatchError;
        public sealed record Validation(IEnumerable<KeyValuePair<string, string[]>> Errors) : PatchError;
        public sealed record Conflict(string Detail) : PatchError;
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

    public async Task<Result<GuildResponses.Guild, PatchError>> PatchAsync(
        GuildId guildId, JsonPatchDocument<GuildResponses.Guild> patch, PatchPermissions permissions,
        CancellationToken token)
    {
        try
        {
            return await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
                (service: this, guildId, patch, permissions),
                static (state, token) => state.service.ApplyPatchAsync(
                    state.guildId, state.patch, state.permissions, token), token);
        }
        catch (Exception exception) when (exception.GetBaseException() is PostgresException { SqlState: var code }
                                          && code is PostgresErrorCodes.SerializationFailure
                                                     or PostgresErrorCodes.DeadlockDetected)
        {
            return new PatchError.Conflict("Guild settings changed. Refresh and try again.");
        }
    }

    private async Task<Result<GuildResponses.Guild, PatchError>> ApplyPatchAsync(
        GuildId guildId, JsonPatchDocument<GuildResponses.Guild> patch, PatchPermissions permissions,
        CancellationToken token)
    {
        // Keep the patch snapshot and any transfer of a Discord server in one transaction.
        dbContext.ChangeTracker.Clear();
        await using var transaction =
            await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var updated = await dbContext.Guilds
            .Where(x => x.Id == guildId)
            .Select(GuildMappers.MapGuildExpression())
            .SingleOrDefaultAsync(token);

        if (updated is null) return new PatchError.NotFound();

        var createdAt = updated.Info.CreatedAt;
        var status = updated.Status;
        var discordId = updated.DiscordInfo.MainDiscordGuildId;
        var errors = new Dictionary<string, string[]>();

        patch.ApplyTo(updated, error =>
        {
            var path = error.Operation.path;

            errors[path] = [.. errors.GetValueOrDefault(path, []), error.ErrorMessage];
        });

        if (errors.Count != 0) return new PatchError.Validation(errors);

        if (updated.Info is null) return Invalid("info", "Guild information is required.");
        if (updated.Requirements is null) return Invalid("requirements", "Admission requirements are required.");
        if (updated.DiscordInfo is null) return Invalid("discordInfo", "Discord information is required.");
        if (updated.Id != guildId) return Invalid("id", "Guild ID is read-only.");
        if (updated.Info.CreatedAt != createdAt) return Invalid("info.createdAt", "Creation time is read-only.");
        if (!Enum.IsDefined(updated.Status)) return Invalid("status", "Unknown guild status.");
        if (updated.Status != status && !permissions.CanChangeStatus)
            return Invalid("status", "Only managers can modify guild status.");

        if (!ValidateGuildRequest(updated.Info, updated.Requirements, updated.DiscordInfo.InviteCode,
                createdAt).TryGetValue(out var validated, out var validationErrors))
            return new PatchError.Validation(validationErrors);

        if (!updated.DiscordInfo.Map().TryGetValue(out var discordInfo, out var discordInfoError))
            return Invalid("discordInfo", discordInfoError);

        if (discordInfo.MainDiscordGuildId is { } newDiscordId && newDiscordId != discordId)
        {
            var otherGuilds = dbContext.Guilds
                .Where(x => x.Id != guildId && x.DiscordInfo.MainDiscordGuildId == newDiscordId);

            if (permissions.CanTransferDiscordServer)
                await otherGuilds.ExecuteUpdateAsync(
                    setters => setters.SetProperty(x => x.DiscordInfo, default(GuildDiscordInfo)), token);
            else if (await otherGuilds.AnyAsync(token))
                return new PatchError.Conflict("Only managers can transfer a Discord server from another guild.");
        }

        var guild = new Guild
        {
            Id = guildId,
            Info = validated.Info,
            Requirements = validated.Requirements,
            Status = updated.Status.Map(),
            DiscordInfo = discordInfo
        };

        await dbContext.UpdateAndSaveAsync(guild, token);
        await transaction.CommitAsync(token);

        return guild.Map();

        static PatchError.Validation Invalid(string field, string message)
            => new(new Dictionary<string, string[]> { [field] = [message] });
    }

    private static Result<(GuildInfo Info, GuildRequirements Requirements), List<KeyValuePair<string, string[]>>>
        ValidateGuildRequest(GuildResponses.GuildInfo info, GuildResponses.GuildRequirements requirements,
                             string? discordInviteCode, DateTimeOffset createdAt)
    {
        var nameResult = Name_5_50.TryCreate(info.Name);
        var shortNameResult = Name_2_6.TryCreate(info.SmallName, "Small name");
        var descriptionResult = Description.TryCreate(info.Description);
        List<KeyValuePair<string, string[]>> validationErrors = [.. requirements.GetValidationErrors()];

        if (!nameResult.TryGetValue(out var name, out var nameError))
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.GuildInfo.Name), [nameError]));

        if (!shortNameResult.TryGetValue(out var smallName, out var shortNameError))
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.GuildInfo.SmallName), [shortNameError]));

        if (!descriptionResult.TryGetValue(out var description, out var descriptionError))
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.GuildInfo.Description), [descriptionError]));

        if (info.Name?.Contains('\0') == true || info.SmallName?.Contains('\0') == true
                                              || info.Description?.Contains('\0') == true)
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.Guild.Info), ["Guild information cannot contain null characters."]));

        if (discordInviteCode is { Length: > 32 })
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.GuildDiscordInfo.InviteCode),
                ["Discord invite code must be 32 characters or less."]));
        else if (discordInviteCode?.Contains('\0') == true)
            validationErrors.Add(new KeyValuePair<string, string[]>(
                nameof(GuildResponses.GuildDiscordInfo.InviteCode),
                ["Discord invite code cannot contain null characters."]));

        if (validationErrors.Count > 0)
            return Failure<(GuildInfo, GuildRequirements), List<KeyValuePair<string, string[]>>>(validationErrors);

        return (new GuildInfo
        {
            Name = name,
            SmallName = smallName,
            Description = description,
            Color = Color.FromArgb(info.Color),
            CreatedAt = createdAt
        }, requirements.Map());
    }

    /// <summary>
    /// Validates the guild creation request and constructs a new Guild object
    /// </summary>
    private Result<Guild, List<KeyValuePair<string, string[]>>> MakeGuildAndValidate(
        GuildResponses.GuildInfo info, GuildResponses.GuildRequirements requirements)
    {
        var validationResult = ValidateGuildRequest(info, requirements, null, timeProvider.GetUtcNow());

        if (!validationResult.TryGetValue(out var validated, out var errors))
            return Failure<Guild, List<KeyValuePair<string, string[]>>>(errors);

        return Success<Guild, List<KeyValuePair<string, string[]>>>(new Guild
        {
            Info = validated.Info,
            Requirements = validated.Requirements,
            Status = Guild.EGuildStatus.Unverified,
            DiscordInfo = default
        });
    }

    internal static Task<GuildId?> LockGuildAsync(ServerDbContext dbContext, GuildId guildId, CancellationToken token)
    {
        // Serialize point names and attachments with context creation and deletion in the same guild.
        const string lockGuild = $$"""
                                   SELECT * FROM "{{nameof(ServerDbContext.Guilds)}}"
                                   WHERE "{{nameof(Guild.Id)}}" = {0} FOR NO KEY UPDATE
                                   """;

        return dbContext.Guilds
            .FromSql(FormattableStringFactory.Create(lockGuild, guildId.Value))
            .Select(x => (GuildId?)x.Id)
            .SingleOrDefaultAsync(token);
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