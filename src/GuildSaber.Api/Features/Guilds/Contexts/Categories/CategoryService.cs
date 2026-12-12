using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Guilds.Contexts.Categories;

public sealed class CategoryService(
    ServerDbContext dbContext,
    AchievementService achievements,
    CategoryStorage storage,
    ILogger<CategoryService> logger)
{
    public closed record SaveError
    {
        public sealed record NotFound : SaveError;
        public sealed record SyncTarget : SaveError;
    }

    public Task<Result<Category, SaveError>> SaveAsync(
        ContextId contextId, CategoryId? categoryId, CategoryInfo info, CancellationToken token)
        => achievements.WithCategoryLockAsync(contextId, (service: this, contextId, categoryId, info),
            static (state, token) => state.service.SaveUnderLockAsync(
                state.contextId, state.categoryId, state.info, token), token);

    private async Task<Result<Category, SaveError>> SaveUnderLockAsync(
        ContextId contextId, CategoryId? categoryId, CategoryInfo info, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();
        var sync = await ContextSyncService.GetForWriteAsync(dbContext, contextId, token);
        if (sync?.TargetContextId == contextId)
            return Failure<Category, SaveError>(new SaveError.SyncTarget());

        Category category;
        if (categoryId is { } id)
        {
            if (await dbContext.Categories.AsTracking()
                    .SingleOrDefaultAsync(x => x.ContextId == contextId && x.Id == id, token) is not { } existing)
                return Failure<Category, SaveError>(new SaveError.NotFound());
            category = existing;
        }
        else
        {
            if (await dbContext.Contexts.Where(x => x.Id == contextId)
                    .Select(x => (GuildId?)x.GuildId).SingleOrDefaultAsync(token) is not { } guildId)
                return Failure<Category, SaveError>(new SaveError.NotFound());
            category = new Category { ContextId = contextId, GuildId = guildId };
            dbContext.Categories.Add(category);
        }

        category.Info = info;
        await dbContext.SaveChangesAsync(token);
        if (sync is not null)
            await SyncAsync(dbContext, sync.TargetContextId, [category], token);
        return category;
    }

    internal static async Task SyncAsync(
        ServerDbContext dbContext, ContextId targetId, IReadOnlyCollection<Category> categories,
        CancellationToken token)
    {
        var ids = categories.Select(x => x.Id);
        var copies = await dbContext.Categories.AsTracking()
            .Where(x => x.ContextId == targetId && x.SourceCategoryId != null && ids.Contains(x.SourceCategoryId.Value))
            .ToDictionaryAsync(x => x.SourceCategoryId!.Value, token);
        foreach (var category in categories)
            if (copies.TryGetValue(category.Id, out var copy))
                copy.Info = category.Info;
            else
                dbContext.Categories.Add(new Category
                {
                    GuildId = category.GuildId, ContextId = targetId, SourceCategoryId = category.Id,
                    Info = category.Info
                });

        await dbContext.SaveChangesAsync(token);
    }

    // S3 writes cannot roll back. Lock the destination before checking sync so a stale copy cannot
    // overwrite a local upload after disconnect, or a local upload race a reconnect.
    internal static Task LockLogosAsync(
        ServerDbContext db, ContextId contextId, CategoryId? categoryId, CancellationToken token)
    {
        const string sql = $$"""
                             SELECT 1 FROM "{{nameof(ServerDbContext.Categories)}}"
                             WHERE "{{nameof(Category.ContextId)}}" = {0}
                               AND ({1}::integer IS NULL OR "{{nameof(Category.Id)}}" = {1})
                             FOR NO KEY UPDATE
                             """;
        return db.Database.ExecuteSqlAsync(FormattableStringFactory.Create(sql, contextId.Value, categoryId?.Value!),
            token);
    }

    internal Task<T> WithLogoLockAsync<TState, T>(
        ContextId contextId, CategoryId categoryId, TState state, Func<TState, CancellationToken, Task<T>> operation,
        CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (dbContext, contextId, categoryId, state, operation), static async (args, token) =>
            {
                await using var transaction = await args.dbContext.Database.BeginTransactionAsync(token);
                await LockLogosAsync(args.dbContext, args.contextId, args.categoryId, token);
                var result = await args.operation(args.state, token);
                await transaction.CommitAsync(token);
                return result;
            }, token);

    internal async Task RefreshLogosAsync(ContextId targetId, CancellationToken token)
    {
        var copies = await dbContext.Categories
            .Where(x => x.ContextId == targetId && x.SourceCategoryId != null)
            .Select(x => new { x.Id, SourceId = x.SourceCategoryId!.Value }).ToArrayAsync(token);
        foreach (var copy in copies)
        {
            var result = await WithLogoLockAsync(targetId, copy.Id, (service: this, targetId, copy),
                static (state, token) => state.service.CopyLogoIfConnectedAsync(
                    state.targetId, state.copy.SourceId, state.copy.Id, token), token);
            if (result.TryGetError(out var error))
                logger.LogWarning("Could not sync logo for category {CategoryId}: {Error}", copy.Id, error);
        }
    }

    internal async Task<UnitResult<string>> UploadLogoAsync(
        ContextId contextId, CategoryId categoryId, Stream png, CancellationToken token)
    {
        var result = await storage.UploadLogoAsync(categoryId, png, token);
        if (result.IsFailure) return result;

        // A disconnected copy with a local logo is no longer an unchanged copy, even if its text matches.
        await dbContext.Categories.Where(x => x.ContextId == contextId && x.Id == categoryId
                                                                       && x.SourceCategoryId != null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SourceCategoryId, (CategoryId?)null), token);

        var copy = await dbContext.Categories
            .Where(x => x.SourceCategoryId == categoryId && dbContext.ContextSyncs.Any(sync
                => sync.SourceContextId == contextId && sync.TargetContextId == x.ContextId))
            .Select(x => new { x.ContextId, x.Id }).SingleOrDefaultAsync(token);
        if (copy is null) return result;

        await LockLogosAsync(dbContext, copy.ContextId, copy.Id, token);
        return await CopyLogoIfConnectedAsync(copy.ContextId, categoryId, copy.Id, token);
    }

    private async Task<UnitResult<string>> CopyLogoIfConnectedAsync(
        ContextId targetId, CategoryId source, CategoryId copy, CancellationToken token)
    {
        if ((await ContextSyncService.GetForWriteAsync(dbContext, targetId, token))?.TargetContextId != targetId
            || !await dbContext.Categories.AnyAsync(
                x => x.ContextId == targetId && x.Id == copy && x.SourceCategoryId == source, token))
            return UnitResult.Success<string>();

        return await storage.CopyLogoAsync(source, copy, token);
    }
}