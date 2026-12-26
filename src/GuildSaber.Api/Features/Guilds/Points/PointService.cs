using System.Data;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Guilds.Points.Http;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Points;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Guilds.Points;

public sealed class PointService(ServerDbContext dbContext, PointCurveService curves)
{
    public closed record CreateError
    {
        public sealed record NotFound : CreateError;
        public sealed record Validation(string Field, string Message) : CreateError;
        public sealed record DuplicateName : CreateError;
    }

    public async Task<Result<PointResponses.Point, CreateError>> CreateAsync(
        GuildId guildId, PointRequests.CreatePoint request, CancellationToken token)
    {
        if (!PointInfo.TryCreate(request.Info.Name, request.Info.Description).TryGetValue(out var info, out var error))
            return new CreateError.Validation("info", error);

        if (!PointCurveService.ValidateSettings(request.CurveSettings).TryGetValue(out var settings, out error))
            return new CreateError.Validation("curveSettings", error);

        var ids = request.ContextIds;

        if (ids.Length == 0 || ids.Distinct().Count() != ids.Length)
            return new CreateError.Validation("contextIds", "Select one or more distinct contexts.");

        var result = await dbContext.ExecuteVerifiedTransactionAsync(
            (service: this, guildId, info, settings, ids),
            static (state, token) => state.service.CreateUnderLockAsync(
                state.guildId, state.info, state.settings, state.ids, token),
            static (db, state, token) => GuildService.LockGuildAsync(db, state.guildId, token),
            IsolationLevel.ReadCommitted, token);

        if (result.TryGetValue(out var point))
            await curves.QueuePointRecalculationAsync(point.Id);

        return result;
    }

    public async Task<bool> AttachAsync(GuildId guildId, PointId pointId, ContextId contextId, CancellationToken token)
    {
        var (found, added) = await dbContext.ExecuteVerifiedTransactionAsync(
            (service: this, guildId, pointId, contextId),
            static (state, token) => state.service.AttachUnderLockAsync(
                state.guildId, state.pointId, state.contextId, token),
            static (db, state, token) => GuildService.LockGuildAsync(db, state.guildId, token),
            IsolationLevel.ReadCommitted, token);

        if (added)
            await curves.QueuePointRecalculationAsync(pointId, contextId);

        return found;
    }

    private async Task<Result<PointResponses.Point, CreateError>> CreateUnderLockAsync(
        GuildId guildId, PointInfo info, CurveSettings settings, ContextId[] ids, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();

        if (await GuildService.LockGuildAsync(dbContext, guildId, token) is null) return new CreateError.NotFound();

        var contexts = await dbContext.Contexts
            .AsTracking()
            .Where(x => x.GuildId == guildId && ((IEnumerable<ContextId>)ids).Contains(x.Id))
            .OrderBy(x => x.Id)
            .ToArrayAsync(token);

        if (contexts.Length != ids.Length)
            return new CreateError.Validation("contextIds", "Select contexts belonging to this guild.");

        var name = info.Name.ToString().Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");

        if (await dbContext.Points.AnyAsync(
                x => x.GuildId == guildId && EF.Functions.ILike(x.Info.Name, name, "!"), token))
            return new CreateError.DuplicateName();

        var point = new Point
        {
            GuildId = guildId,
            Info = info,
            CurveSettings = settings,
            WeightingSettings = WeightingSettings.Default,
            ModifierValues = default
        };

        dbContext.Points.Add(point);

        foreach (var context in contexts)
        {
            context.Points ??= [];
            context.Points.Add(point);
        }

        await dbContext.SaveChangesAsync(token);

        return point.Map(contexts.Select(x => x.Id).ToArray());
    }

    private async Task<(bool Found, bool Added)> AttachUnderLockAsync(
        GuildId guildId, PointId pointId, ContextId contextId, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();

        if (await GuildService.LockGuildAsync(dbContext, guildId, token) is null) return default;

        var pair = await (
                from context in dbContext.Contexts
                join point in dbContext.Points on context.GuildId equals point.GuildId
                where context.GuildId == guildId && context.Id == contextId && point.Id == pointId
                select new { Context = context, Point = point, Attached = context.Points.Any(p => p.Id == pointId) })
            .AsTracking()
            .SingleOrDefaultAsync(token);

        if (pair is null) return default;
        if (pair.Attached) return (true, false);

        pair.Context.Points ??= [];
        pair.Context.Points.Add(pair.Point);
        await dbContext.SaveChangesAsync(token);

        return (true, true);
    }
}