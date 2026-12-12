using System.Data;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Snapshots;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.RankedMaps.Pipelines;

public sealed class CopyContextRankingsPipeline(
    ServerDbContext dbContext,
    TimeProvider timeProvider,
    EditRankedMapPipeline editPipeline,
    MemberStatsPipeline memberStats)
{
    private const int MapBatchSize = 256;

    public sealed record CopySummary(int RankedMapCount, int CategoryCount);

    public closed record CopyError
    {
        public sealed record ContextNotFound : CopyError;
        public sealed record InvalidTarget : CopyError;
        public sealed record SyncActive : CopyError;
        public sealed record TargetNotEmpty : CopyError;
    }

    public Task<Result<CopySummary, CopyError>> ExecuteAsync(
        ContextId sourceId, ContextId targetId, PlayerId managerId, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (pipeline: this, sourceId, targetId, managerId),
            static (state, cancellationToken) => state.pipeline.CopyAsync(
                state.sourceId, state.targetId, state.managerId, cancellationToken), token);

    private async Task<Result<CopySummary, CopyError>> CopyAsync(
        ContextId sourceId, ContextId targetId, PlayerId managerId, CancellationToken token)
    {
        if (sourceId == targetId)
            return Failure<CopySummary, CopyError>(new CopyError.InvalidTarget());

        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, token);
            var guilds = await dbContext.Contexts.Where(x => x.Id == sourceId || x.Id == targetId)
                .Select(x => x.GuildId).ToArrayAsync(token);
            if (guilds.Length != 2)
                return Failure<CopySummary, CopyError>(new CopyError.ContextNotFound());
            if (guilds[0] != guilds[1])
                return Failure<CopySummary, CopyError>(new CopyError.InvalidTarget());
            if (await dbContext.Contexts.AnyAsync(x => x.Id == targetId &&
                                                       (x.Categories.Any() || x.RankedMaps.Any() ||
                                                        x.RequestThreads.Any()), token))
                return Failure<CopySummary, CopyError>(new CopyError.TargetNotEmpty());

            if (await dbContext.ContextSyncs.AnyAsync(
                    x => x.SourceContextId == targetId || x.TargetContextId == targetId, token))
                return Failure<CopySummary, CopyError>(new CopyError.SyncActive());

            var summary = await CopyIntoEmptyContextAsync(dbContext, guilds[0], sourceId, targetId, managerId,
                timeProvider.GetUtcNow(), token);
            await transaction.CommitAsync(token);
            return Success<CopySummary, CopyError>(summary);
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    internal static async Task<CopySummary> CopyIntoEmptyContextAsync(
        ServerDbContext dbContext, GuildId guildId, ContextId sourceId, ContextId targetId, PlayerId managerId,
        DateTimeOffset now, CancellationToken token)
    {
        // Old, unranked threads keep their proposal history but no longer represent an active copy.
        await dbContext.MapRequestThreads.Where(x => x.ContextId == targetId && x.SourceThreadId != null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SourceThreadId, (MapRequestThreadId?)null),
                token);

        var categories = await dbContext.Categories.Where(x => x.ContextId == sourceId)
            .ToDictionaryAsync(x => x.Id,
                x => new Category
                {
                    GuildId = guildId, ContextId = targetId, SourceCategoryId = x.Id, Info = x.Info
                }, token);
        dbContext.Categories.AddRange(categories.Values);
        await dbContext.SaveChangesAsync(token);

        var playModes = await dbContext.PlayModes.ToDictionaryAsync(x => x.Id, x => x.Name, token);
        var mapCount = 0;
        var cursor = new RankedMapId(0);
        while (true)
        {
            var maps = await dbContext.RankedMaps
                .Where(x => x.ContextId == sourceId && x.Id > cursor)
                .OrderBy(x => x.Id)
                .Take(MapBatchSize)
                .Select(x => new
                {
                    x.Id, x.ThreadId, x.Info, x.Requirements, x.Rating, x.MapVersions,
                    CategoryIds = x.Categories.Select(category => category.Id).ToArray()
                })
                .AsSplitQuery().ToArrayAsync(token);
            if (maps.Length == 0)
                break;

            dbContext.Categories.AttachRange(categories.Values);
            foreach (var map in maps)
            {
                var mapCategories = map.CategoryIds.Select(id => categories[id]).ToArray();
                dbContext.RankedMaps.Add(new RankedMap
                {
                    GuildId = guildId, ContextId = targetId, Info = map.Info,
                    Requirements = map.Requirements, Rating = map.Rating,
                    Categories = mapCategories.ToList(),
                    MapVersions = map.MapVersions.Select(version => new MapVersion
                    {
                        SongId = version.SongId, SongDifficultyId = version.SongDifficultyId,
                        PlayModeId = version.PlayModeId, AddedAt = version.AddedAt, Order = version.Order
                    }).ToList(),
                    Thread = new MapRequestThread
                    {
                        ContextId = targetId, SourceThreadId = map.ThreadId, CreatedAt = now,
                        Proposals =
                        [
                            new AcceptedProposal
                            {
                                CreatedAt = now, SubmittedAt = now, AcceptedAt = now, AcceptedById = managerId,
                                Comment = $"Copied from context {sourceId}.",
                                Change = new MapProposalChange.Rank
                                {
                                    Requirements = map.Requirements,
                                    Rating = new MapProposalRating
                                    {
                                        AccStar = map.Rating.AccStar, DiffStar = map.Rating.DiffStar
                                    },
                                    MapVersions = map.MapVersions.Select(version => new MapProposalVersion
                                    {
                                        SongDifficultyId = version.SongDifficultyId,
                                        PlayModeId = version.PlayModeId,
                                        PlayModeName = playModes[version.PlayModeId],
                                        Order = version.Order
                                    }).ToList(),
                                    Categories = mapCategories.Select(category => new MapProposalCategory
                                    {
                                        CategoryId = category.Id, Name = category.Info.Name
                                    }).ToList()
                                }
                            }
                        ]
                    }
                });
            }

            await dbContext.SaveChangesAsync(token);
            dbContext.ChangeTracker.Clear();
            cursor = maps[^1].Id;
            mapCount += maps.Length;
        }

        return new CopySummary(mapCount, categories.Count);
    }

    public async Task RefreshScoresAsync(ContextId contextId, CancellationToken token)
    {
        var context = await dbContext.Contexts.Include(x => x.Points)
            .SingleOrDefaultAsync(x => x.Id == contextId, token);
        if (context is null)
            return;

        var players = dbContext.ContextMembers.Where(x => x.ContextId == contextId).Select(x => x.PlayerId);
        var cursor = new RankedMapId(0);
        while (true)
        {
            var mapIds = await dbContext.RankedMaps
                .Where(map => map.ContextId == contextId && map.Id > cursor
                                                         && map.MapVersions.Any(version => dbContext.Scores.Any(score =>
                                                             score.SongDifficultyId == version.SongDifficultyId
                                                             && players.Contains(score.PlayerId))))
                .OrderBy(map => map.Id)
                .Select(map => map.Id)
                .Take(MapBatchSize)
                .ToArrayAsync(token);
            foreach (var mapId in mapIds)
                await editPipeline.ExecuteAsync(mapId, refreshMemberStats: false, token);

            if (mapIds.Length < MapBatchSize) break;
            cursor = mapIds[^1];
        }

        await memberStats.ExecuteAsync(context, players, token: token);
    }
}