using System.Data;
using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Features.Guilds.Contexts.Categories;
using GuildSaber.Api.Features.RankedMaps;
using GuildSaber.Api.Features.RankedMaps.Pipelines;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace GuildSaber.Api.Features.Guilds.Contexts;

public sealed class ContextSyncService(
    ServerDbContext dbContext,
    RankedMapLimitService limits,
    TimeProvider timeProvider,
    IHeavyBackgroundTaskQueue queue,
    IServiceScopeFactory scopeFactory)
{
    public closed record WriteError
    {
        public sealed record NotFound : WriteError;
        public sealed record Conflict(string Detail) : WriteError;
        public sealed record RankingsInUse(AchievementId[] AchievementIds) : WriteError;
    }

    // Keep the link until the mirrored write commits. Concurrent writers can share this lock,
    // but disconnecting the pair must wait, including while a proposal waits for score locks.
    internal static Task<ContextSync?> GetForWriteAsync(
        ServerDbContext db, ContextId contextId, CancellationToken token)
    {
        const string sql = $$"""
                             SELECT * FROM "{{nameof(ServerDbContext.ContextSyncs)}}"
                             WHERE "{{nameof(ContextSync.SourceContextId)}}" = {0}
                                OR "{{nameof(ContextSync.TargetContextId)}}" = {0}
                             FOR KEY SHARE
                             """;
        return db.ContextSyncs.FromSql(FormattableStringFactory.Create(sql, contextId.Value))
            .SingleOrDefaultAsync(token);
    }

    public Task<UnitResult<WriteError>> EnableAsync(
        GuildId guildId, ContextId sourceId, ContextId targetId, PlayerId playerId, CancellationToken token)
        => ChangeAsync(targetId, (service: this, guildId, sourceId, targetId, playerId),
            static (state, token) => state.service.EnableUnderLockAsync(
                state.guildId, state.sourceId, state.targetId, state.playerId, token), token);

    public Task<UnitResult<WriteError>> ClearRankingsAsync(GuildId guildId, ContextId contextId,
                                                           CancellationToken token)
        => ChangeAsync(contextId, (service: this, guildId, contextId),
            static (state, token) => state.service.ClearUnderLockAsync(state.guildId, state.contextId, token), token);

    private async Task<UnitResult<WriteError>> ChangeAsync<TState>(
        ContextId contextId, TState state, Func<TState, CancellationToken, Task<Result<bool, WriteError>>> change,
        CancellationToken token)
    {
        var result = await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (dbContext, state, change), static async (args, token) =>
            {
                try
                {
                    await using var transaction = await args.dbContext.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable, token);
                    var result = await args.change(args.state, token);
                    if (result.IsSuccess)
                        await transaction.CommitAsync(token);
                    return result;
                }
                catch (Exception exception) when ((exception as PostgresException ??
                                                   exception.InnerException as PostgresException) is
                                                  { SqlState: var code }
                                                  && (code is PostgresErrorCodes.UniqueViolation
                                                              or PostgresErrorCodes.ForeignKeyViolation
                                                      || ExecutionStrategy.Current?.RetriesOnFailure is not true
                                                      && code is PostgresErrorCodes.SerializationFailure
                                                                 or PostgresErrorCodes.DeadlockDetected))
                {
                    return Failure<bool, WriteError>(new WriteError.Conflict(
                        "The rankings or sync settings changed. Refresh and try again."));
                }
                finally
                {
                    args.dbContext.ChangeTracker.Clear();
                }
            }, token);

        if (!result.TryGetValue(out var changed, out var error))
            return Failure(error);

        if (changed)
            await queue.QueueBackgroundWorkItemAsync(async workerToken =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<CopyContextRankingsPipeline>()
                    .RefreshScoresAsync(contextId, workerToken);
                await scope.ServiceProvider.GetRequiredService<CategoryService>()
                    .RefreshLogosAsync(contextId, workerToken);
            });

        return UnitResult.Success<WriteError>();
    }

    private async Task<Result<bool, WriteError>> EnableUnderLockAsync(
        GuildId guildId, ContextId sourceId, ContextId targetId, PlayerId playerId, CancellationToken token)
    {
        if (await dbContext.Contexts.CountAsync(
                x => x.GuildId == guildId && (x.Id == sourceId || x.Id == targetId), token) != 2)
            return Failure<bool, WriteError>(new WriteError.NotFound());

        var current = await dbContext.ContextSyncs.SingleOrDefaultAsync(x => x.GuildId == guildId, token);
        if (current is not null)
            return current.SourceContextId == sourceId && current.TargetContextId == targetId
                ? Success<bool, WriteError>(false)
                : Failure<bool, WriteError>(
                    new WriteError.Conflict("Disable the current sync before changing contexts."));

        var sourceCount = await dbContext.RankedMaps.CountAsync(x => x.ContextId == sourceId, token);
        if (await dbContext.Contexts.AnyAsync(
                x => x.Id == targetId && (x.Categories.Any() || x.RankedMaps.Any()), token))
        {
            if (!await IsMatchingCopyAsync(sourceId, targetId, sourceCount, token))
                return Failure<bool, WriteError>(new WriteError.Conflict(
                    "The target has different rankings or categories. Choose an empty target or clear its rankings first."));
        }
        else
        {
            if (sourceCount > 0 && limits.ValidateRankedMapCreationLimit(
                    await limits.GetCurrentGuildRankedMapCount(guildId, token),
                    await limits.GetBoostsCountsAsync(guildId, token), sourceCount).TryGetError(out var limit))
                return Failure<bool, WriteError>(new WriteError.Conflict(
                    $"Copying {sourceCount} maps would exceed this guild's limit of {limit.max} ranked maps."));

            await CopyContextRankingsPipeline.CopyIntoEmptyContextAsync(
                dbContext, guildId, sourceId, targetId, playerId, timeProvider.GetUtcNow(), token);
        }

        dbContext.ContextSyncs.Add(new ContextSync
        {
            GuildId = guildId, SourceContextId = sourceId, TargetContextId = targetId
        });
        await dbContext.SaveChangesAsync(token);
        return Success<bool, WriteError>(true);
    }

    // Only reconnect known copies. Names and chart IDs alone are not unique within a context.
    private async Task<bool> IsMatchingCopyAsync(
        ContextId sourceId, ContextId targetId, int sourceCount, CancellationToken token)
    {
        var categories = await dbContext.Categories.Where(x => x.ContextId == sourceId)
            .ToDictionaryAsync(x => x.Id, x => x.Info, token);
        await CategoryService.LockLogosAsync(dbContext, targetId, null, token);
        var copies = await dbContext.Categories.Where(x => x.ContextId == targetId)
            .Select(x => new { x.SourceCategoryId, x.Info }).ToArrayAsync(token);
        if (categories.Count != copies.Length || copies.Any(x => x.SourceCategoryId is not { } id
                                                                 || !categories.TryGetValue(id, out var info)
                                                                 || x.Info != info))
            return false;

        var targets = dbContext.RankedMaps.Where(x => x.ContextId == targetId);
        if (await targets.CountAsync(token) != sourceCount)
            return false;

        var matches = from source in dbContext.RankedMaps
                      where source.ContextId == sourceId
                      join target in targets on source.ThreadId equals target.Thread.SourceThreadId
                      select new
                      {
                          source.Id, source.Info, source.Requirements, source.Rating,
                          TargetInfo = target.Info, TargetRequirements = target.Requirements,
                          TargetRating = target.Rating,
                          Categories = source.Categories.Select(x => (CategoryId?)x.Id).ToArray(),
                          TargetCategories = target.Categories.Select(x => x.SourceCategoryId).ToArray(),
                          Versions = source.MapVersions
                              .Select(x => new { x.SongDifficultyId, x.PlayModeId, x.Order, x.AddedAt }).ToArray(),
                          TargetVersions = target.MapVersions
                              .Select(x => new { x.SongDifficultyId, x.PlayModeId, x.Order, x.AddedAt }).ToArray()
                      };
        var cursor = new RankedMapId(0);
        var count = 0;
        while (count < sourceCount)
        {
            var batch = await matches.Where(x => x.Id > cursor).OrderBy(x => x.Id).Take(256)
                .AsSplitQuery().ToArrayAsync(token);
            if (batch.Length == 0 || batch.Any(x => x.Info != x.TargetInfo || x.Requirements != x.TargetRequirements
                                                                           || x.Rating != x.TargetRating
                                                                           || !x.Categories.ToHashSet()
                                                                               .SetEquals(x.TargetCategories)
                                                                           || !x.Versions.ToHashSet()
                                                                               .SetEquals(x.TargetVersions)))
                return false;

            cursor = batch[^1].Id;
            count += batch.Length;
        }

        return true;
    }

    private async Task<Result<bool, WriteError>> ClearUnderLockAsync(
        GuildId guildId, ContextId contextId, CancellationToken token)
    {
        if (!await dbContext.Contexts.AnyAsync(x => x.GuildId == guildId && x.Id == contextId, token))
            return Failure<bool, WriteError>(new WriteError.NotFound());

        if (await dbContext.ContextSyncs.AnyAsync(
                x => x.SourceContextId == contextId || x.TargetContextId == contextId, token))
            return Failure<bool, WriteError>(new WriteError.Conflict("Disable context sync before clearing rankings."));

        await AchievementService.LockContextAsync(dbContext, contextId, token);
        var achievements = dbContext.Achievements.Where(x => x.ContextId == contextId);
        var blockers = await achievements.Where(x => x.CompletionXpCategoryId != null).Select(x => x.Id)
            .Union(achievements.OfType<PassAchievement>().Where(x => x.PoolCategories.Any()).Select(x => x.Id))
            .Union(achievements.OfType<XpThresholdAchievement>().Where(x => x.RequiredXpCategoryId != null)
                .Select(x => x.Id))
            .Union(achievements.OfType<RankedMapListAchievement>().Where(x => x.RankedMaps.Any()).Select(x => x.Id))
            .OrderBy(x => x).ToArrayAsync(token);
        if (blockers.Length > 0)
            return Failure<bool, WriteError>(new WriteError.RankingsInUse(blockers));

        var maps = dbContext.RankedMaps.Where(x => x.ContextId == contextId);
        await RankedScoreUpdateRankPipeline.LockMapsAsync(await maps.Select(x => x.Id).ToArrayAsync(token),
            dbContext, token);
        var removedMaps = await maps.ExecuteDeleteAsync(token);
        var removedCategories =
            await dbContext.Categories.Where(x => x.ContextId == contextId).ExecuteDeleteAsync(token);
        return Success<bool, WriteError>(removedMaps + removedCategories > 0);
    }
}