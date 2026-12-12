using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Http;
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
    HybridCache cache)
{
    public closed record CreateError
    {
        public sealed record NotFound : CreateError;
        public sealed record LimitReached(GuildResponses.ContextLimit Limit) : CreateError;
    }

    public async Task<GuildResponses.ContextLimit?> GetLimitAsync(GuildId guildId, CancellationToken token)
    {
        var usage = await dbContext.Guilds.Where(x => x.Id == guildId)
            .Select(x => new
            {
                Current = x.Contexts.Count,
                BoostPoints = x.Boosts.Sum(boost => boost.Type == Boost.EBoostType.Tier1 ? 1
                    : boost.Type == Boost.EBoostType.Tier2                               ? 2
                    : boost.Type == Boost.EBoostType.Tier3                               ? 3 : 0)
            }).SingleOrDefaultAsync(token);
        if (usage is null) return null;

        var required = settings.Value.RequiredBoostPoints;
        return new GuildResponses.ContextLimit(usage.Current,
            usage.Current >= 2 || usage.BoostPoints >= required ? 2 : 1,
            usage.BoostPoints, required);
    }

    public async Task<Result<GuildResponses.GuildContext, CreateError>> CreateAsync(
        GuildId guildId, ContextInfo info, CancellationToken token)
    {
        var result = await dbContext.Database.CreateExecutionStrategy().ExecuteAsync((service: this, guildId, info),
            static (state, token) => state.service.CreateUnderLockAsync(state.guildId, state.info, token), token);
        if (result.IsSuccess)
            await cache.RemoveByTagAsync(ScoreAddOrUpdatePipeline.PlayerContextsCacheTag, token);
        return result;
    }

    private async Task<Result<GuildResponses.GuildContext, CreateError>> CreateUnderLockAsync(
        GuildId guildId, ContextInfo info, CancellationToken token)
    {
        // Concurrent requests for the last slot must see the previous creation before checking the limit.
        const string lockGuild =
            $$"""SELECT 1 FROM "{{nameof(ServerDbContext.Guilds)}}" WHERE "{{nameof(Guild.Id)}}" = {0} FOR NO KEY UPDATE""";
        const string addMembers =
            $$"""
              INSERT INTO "{{nameof(ServerDbContext.ContextMembers)}}"
                  ("{{nameof(ContextMember.GuildId)}}", "{{nameof(ContextMember.ContextId)}}", "{{nameof(ContextMember.PlayerId)}}")
              SELECT "{{nameof(ContextMember.GuildId)}}", {0}, "{{nameof(ContextMember.PlayerId)}}"
              FROM "{{nameof(ServerDbContext.ContextMembers)}}"
              WHERE "{{nameof(ContextMember.GuildId)}}" = {1} AND "{{nameof(ContextMember.ContextId)}}" = {2}
              """;

        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(token);
        await dbContext.Database.ExecuteSqlAsync(FormattableStringFactory.Create(lockGuild, guildId.Value), token);
        if (await GetLimitAsync(guildId, token) is not { } limit)
            return Failure<GuildResponses.GuildContext, CreateError>(new CreateError.NotFound());
        if (limit.Current >= limit.Maximum)
            return Failure<GuildResponses.GuildContext, CreateError>(new CreateError.LimitReached(limit));

        var original = await dbContext.Contexts.AsTracking().Include(x => x.Points)
            .FirstOrDefaultAsync(x => x.GuildId == guildId && x.Type == Context.EContextType.Default, token);
        var context = new Context
        {
            GuildId = guildId, Type = Context.EContextType.Custom, Info = info,
            Points = original is null ? [] : [.. original.Points]
        };
        dbContext.Contexts.Add(context);
        await dbContext.SaveChangesAsync(token);
        if (original is not null)
            await dbContext.Database.ExecuteSqlAsync(
                FormattableStringFactory.Create(addMembers, context.Id.Value, guildId.Value, original.Id.Value), token);

        await transaction.CommitAsync(token);
        return context.Map();
    }
}