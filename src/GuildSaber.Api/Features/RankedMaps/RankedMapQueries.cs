using System.Text.Json;
using System.Text.Json.Serialization;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Features.RankedScores.Http;
using GuildSaber.Api.Shared;
using GuildSaber.Database.Contexts.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using static GuildSaber.Api.Features.RankedMaps.Http.RankedMapRequests;
using static GuildSaber.Api.Features.RankedMaps.Http.RankedMapResponses;

namespace GuildSaber.Api.Features.RankedMaps;

internal sealed class RankedMapQueries(ServerDbContext dbContext, HybridCache cache, IServiceScopeFactory scopes)
{
    private static readonly Func<ServerDbContext, ContextId, PlayerId, RankedMapId[],
        IAsyncEnumerable<RankedScoreResponses.RankedScore>> _selectedScores =
        EF.CompileAsyncQuery((ServerDbContext db, ContextId contextId, PlayerId playerId, RankedMapId[] mapIds) => db
            .RankedScores
            .Where(score => score.ContextId == contextId && score.PlayerId == playerId && score.IsSelected
                            && ((IEnumerable<RankedMapId>)mapIds).Contains(score.RankedMapId))
            .Select(score => score.Map()));

    internal readonly record struct MapPage(
        ContextId ContextId,
        Filters Filters,
        int Page,
        int PageSize,
        ERankedMapSorter SortBy,
        EOrder Order)
    {
        // Share only the in-flight public map query. Scores, XP and visible achievements are read per request.
        private static readonly HybridCacheEntryOptions _inFlight = new()
        {
            Flags = HybridCacheEntryFlags.DisableLocalCache | HybridCacheEntryFlags.DisableDistributedCache
        };

        private static readonly JsonSerializerOptions _keyOptions = new()
        {
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        internal async ValueTask<PagedList<RankedMapSimple>> ReadAsync(
            ServerDbContext db, PlayerId playerId, HybridCache cache, IServiceScopeFactory scopes,
            CancellationToken token)
        {
            if (Page != 1 || !string.IsNullOrEmpty(Filters.Search)
                          || Filters.RankedScoreTypes != RankedScoreRequests.ERankedScoreType.None
                          || SortBy == ERankedMapSorter.RankedScoreTime)
                return await QueryAsync(db, playerId, token);

            // A request made after a map edit must not join an older page still being read.
            var snapshot = await db.CurrentSnapshot().SingleAsync(token);

            return await ReadPublicAsync(snapshot, cache, scopes, token);
        }

        internal ValueTask<PagedList<RankedMapSimple>> ReadPublicAsync(
            string snapshot, HybridCache cache, IServiceScopeFactory scopes, CancellationToken token)
        {
            var key = $"RankedMapPage_{snapshot}_{JsonSerializer.Serialize(this, _keyOptions)}";

            return cache.GetOrCreateAsync(key, (scopes, query: this), static async (state, token) =>
            {
                await using var scope = state.scopes.CreateAsyncScope();
                var context = scope.ServiceProvider.GetRequiredService<ServerDbContext>();

                return await state.query.QueryAsync(context, null, token);
            }, _inFlight, cancellationToken: token);
        }

        private async ValueTask<PagedList<RankedMapSimple>> QueryAsync(
            ServerDbContext db, PlayerId? playerId, CancellationToken token)
        {
            var contextId = ContextId;
            var matches = db.RankedMaps
                .AsSingleQuery()
                .Where(map => map.ContextId == contextId)
                .ApplyFilters(Filters, playerId)
                .ApplySortOrder(SortBy, Order, playerId)
                .Select(RankedMapMappers.MapRankedMapSimpleExpression());

            if (Page != 1 || Filters.Search is not { Length: SongHash.ExactLength })
                return await matches.ToPagedListAsync(Page, PageSize, token);

            // Most songs fit on the first page, so the results already give us the total.
            var maps = await matches.Take(PageSize).ToArrayAsync(token);
            var count = maps.Length < PageSize ? maps.Length : await matches.CountAsync(token);

            return new PagedList<RankedMapSimple>(maps, Page, PageSize, count);
        }
    }

    internal async Task<PagedList<RankedMapWithScores>> ReadWithScoresAsync(
        ContextId contextId, PlayerId playerId, PlayerId? viewer, Filters filters, int page, int pageSize,
        ERankedMapSorter sortBy, EOrder order, CancellationToken token)
    {
        var query = new MapPage(contextId, filters, page, pageSize, sortBy, order);
        var maps = await query.ReadAsync(dbContext, playerId, cache, scopes, token);

        if (maps.Data.Length == 0)
            return new PagedList<RankedMapWithScores>([], page, pageSize, maps.TotalCount);

        // Restrict both joins to this page before expanding achievement pools or score and device details.
        var mapIds = maps.Data.Select(map => map.Id).ToArray();
        var achievements = await dbContext.RankedMaps
            .AsSingleQuery()
            .Where(map => map.ContextId == contextId && ((IEnumerable<RankedMapId>)mapIds).Contains(map.Id))
            .Select(RankedMapMappers.MapAchievementsExpression(playerId,
                AchievementMappers.VisibleTo(dbContext, viewer)))
            .ToDictionaryAsync(map => map.Id, token);
        var scores = await _selectedScores(dbContext, contextId, playerId, mapIds)
            .ToLookupAsync(score => score.RankedMapId, cancellationToken: token);
        var data = maps.Data
            .Where(map => achievements.ContainsKey(map.Id))
            .Select(map => RankedMapMappers.WithScores(map, scores[map.Id].ToArray(), achievements[map.Id]))
            .ToArray();

        return new PagedList<RankedMapWithScores>(data, page, pageSize, maps.TotalCount);
    }
}