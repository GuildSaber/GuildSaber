using System.Data;
using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Boosts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Features.Guilds.Contexts;

public sealed class GuildContextService(
    ServerDbContext dbContext,
    IOptions<GuildContextSettings> settings,
    HybridCache cache,
    IHostApplicationLifetime lifetime)
{
    public closed record CreateError
    {
        public sealed record NotFound : CreateError;
        public sealed record LimitReached(GuildResponses.ContextLimit Limit) : CreateError;
    }

    public closed record DeleteError
    {
        public sealed record NotFound : DeleteError;
        public sealed record DefaultContext : DeleteError;
        public sealed record NameMismatch : DeleteError;
        public sealed record SyncActive(GuildResponses.ContextSync Sync) : DeleteError;
    }

    public async Task<GuildResponses.ContextLimit?> GetLimitAsync(GuildId guildId, CancellationToken token)
    {
        var usage = await dbContext.Guilds
            .Where(x => x.Id == guildId)
            .Select(x => new
            {
                Current = x.Contexts.Count,
                BoostPoints = x.Boosts.Sum(boost => boost.Type == Boost.EBoostType.Tier1 ? 1
                    : boost.Type == Boost.EBoostType.Tier2                               ? 2
                    : boost.Type == Boost.EBoostType.Tier3                               ? 3 : 0)
            })
            .SingleOrDefaultAsync(token);

        if (usage is null) return null;

        var required = settings.Value.RequiredBoostPoints;

        return new GuildResponses.ContextLimit(usage.Current,
            usage.Current >= 2 || usage.BoostPoints >= required ? 2 : 1,
            usage.BoostPoints, required);
    }

    public async Task<Result<GuildResponses.GuildContext, CreateError>> CreateAsync(
        GuildId guildId, ContextInfo info, CancellationToken token)
    {
        var result = await dbContext.ExecuteVerifiedTransactionAsync(
            (service: this, guildId, info),
            static (state, token) => state.service.CreateUnderLockAsync(state.guildId, state.info, token),
            static (db, state, token) => GuildService.LockGuildAsync(db, state.guildId, token),
            IsolationLevel.ReadCommitted, token);

        if (result.IsSuccess) await ClearCachesAsync(result.Value.Id);

        return result;
    }

    private async Task<Result<GuildResponses.GuildContext, CreateError>> CreateUnderLockAsync(
        GuildId guildId, ContextInfo info, CancellationToken token)
    {
        // Concurrent requests for the last slot must see the previous creation before checking the limit.
        const string addMembers =
            $$"""
              INSERT INTO "{{nameof(ServerDbContext.ContextMembers)}}"
                  ("{{nameof(ContextMember.GuildId)}}", "{{nameof(ContextMember.ContextId)}}", "{{nameof(ContextMember.PlayerId)}}")
              SELECT "{{nameof(ContextMember.GuildId)}}", {0}, "{{nameof(ContextMember.PlayerId)}}"
              FROM "{{nameof(ServerDbContext.ContextMembers)}}"
              WHERE "{{nameof(ContextMember.GuildId)}}" = {1} AND "{{nameof(ContextMember.ContextId)}}" = {2}
              """;

        dbContext.ChangeTracker.Clear();

        await GuildService.LockGuildAsync(dbContext, guildId, token);

        if (await GetLimitAsync(guildId, token) is not { } limit)
            return Failure<GuildResponses.GuildContext, CreateError>(new CreateError.NotFound());
        if (limit.Current >= limit.Maximum)
            return Failure<GuildResponses.GuildContext, CreateError>(new CreateError.LimitReached(limit));

        var original = await dbContext.Contexts
            .AsTracking()
            .Include(x => x.Points)
            .FirstOrDefaultAsync(x => x.GuildId == guildId && x.Type == Context.EContextType.Default, token);
        var context = new Context
        {
            GuildId = guildId, Type = Context.EContextType.Custom, Info = info,
            Points = original is null ? [] : [.. original.Points],
            Categories = []
        };

        dbContext.Contexts.Add(context);
        await dbContext.SaveChangesAsync(token);
        if (original is not null)
            await dbContext.Database.ExecuteSqlAsync(
                FormattableStringFactory.Create(addMembers, context.Id.Value, guildId.Value, original.Id.Value), token);

        return context.Map();
    }

    public async Task<UnitResult<DeleteError>> DeleteAsync(
        GuildId guildId, ContextId contextId, string confirmName, CancellationToken token)
    {
        var result = await dbContext.ExecuteVerifiedTransactionAsync(
            (service: this, guildId, contextId, confirmName),
            static (state, token) => state.service.DeleteUnderLockAsync(
                state.guildId, state.contextId, state.confirmName, token),
            static (db, state, token) => GuildService.LockGuildAsync(db, state.guildId, token),
            IsolationLevel.ReadCommitted, token);

        if (result.IsSuccess) await ClearCachesAsync(contextId);

        return result;
    }

    private async Task<UnitResult<DeleteError>> DeleteUnderLockAsync(
        GuildId guildId, ContextId contextId, string confirmName, CancellationToken token)
    {
        const string lockContext = $$"""
                                     SELECT * FROM "{{nameof(ServerDbContext.Contexts)}}"
                                     WHERE "{{nameof(Context.GuildId)}}" = {0} AND "{{nameof(Context.Id)}}" = {1}
                                     FOR NO KEY UPDATE
                                     """;
        const string lockReferences =
            $$"""SELECT 1 FROM "{{nameof(ServerDbContext.Contexts)}}" WHERE "{{nameof(Context.Id)}}" = {0} FOR UPDATE""";

        await GuildService.LockGuildAsync(dbContext, guildId, token);

        var context = await dbContext.Contexts
            .FromSql(FormattableStringFactory.Create(lockContext, guildId.Value, contextId.Value))
            .Select(x => new { x.Type, x.Info.Name })
            .SingleOrDefaultAsync(token);

        if (context is null) return Failure<DeleteError>(new DeleteError.NotFound());
        if (context.Type == Context.EContextType.Default) return Failure<DeleteError>(new DeleteError.DefaultContext());
        if (context.Name != confirmName) return Failure<DeleteError>(new DeleteError.NameMismatch());

        var sync = dbContext.ContextSyncs
            .Where(x => x.SourceContextId == contextId || x.TargetContextId == contextId)
            .Select(GuildMappers.MapContextSyncExpression);

        if (await sync.SingleOrDefaultAsync(token) is { } active)
            return Failure<DeleteError>(new DeleteError.SyncActive(active));

        await RankedScoreUpdateRankPipeline.LockContextMapsAsync(contextId, dbContext, token);

        // Let in-flight score writes finish before blocking new foreign keys, including either end of a sync.
        await dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(lockReferences, contextId.Value),
            token);

        if (await sync.SingleOrDefaultAsync(token) is { } connected)
            return Failure<DeleteError>(new DeleteError.SyncActive(connected));

        await dbContext.Contexts
            .Where(x => x.GuildId == guildId && x.Id == contextId)
            .ExecuteDeleteAsync(token);

        return UnitResult.Success<DeleteError>();
    }

    private async Task ClearCachesAsync(ContextId contextId)
    {
        // A disconnect after commit must not leave the deleted context in the scoring or permission caches.
        await GuildPermissionHandler.ClearContextAsync(contextId, cache, lifetime.ApplicationStopping);
        await cache.RemoveByTagAsync(ScoreAddOrUpdatePipeline.PlayerContextsCacheTag, lifetime.ApplicationStopping);
    }
}