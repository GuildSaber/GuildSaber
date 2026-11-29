using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses;
using static GuildSaber.Api.Features.Guilds.Achievements.Services.AchievementService;

namespace GuildSaber.Api.Features.Guilds.Achievements.Lines;

public sealed class AchievementLineService(ServerDbContext dbContext, AchievementService achievements)
{
    public Task<Result<AchievementLineResponses.LineDefinition, SaveError>> SaveAsync(
        ContextId contextId, AchievementLineId? lineId, AchievementLineRequests.Definition request,
        CancellationToken token)
        => achievements.WithContextLockAsync(contextId, (service: this, contextId, lineId, request),
            static (state, token) => state.service.SaveUnderLockAsync(
                state.contextId, state.lineId, state.request, token), token);

    private async Task<Result<AchievementLineResponses.LineDefinition, SaveError>> SaveUnderLockAsync(
        ContextId contextId, AchievementLineId? lineId, AchievementLineRequests.Definition request,
        CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();
        if (lineId is null && !await dbContext.Contexts.AnyAsync(x => x.Id == contextId, token))
            return new SaveError.NotFound();

        var line = lineId is { } id
            ? await dbContext.AchievementLines.AsTracking().Include(x => x.Checkpoints)
                .SingleOrDefaultAsync(x => x.ContextId == contextId && x.Id == id, token)
            : new AchievementLine { ContextId = contextId, Name = request.Name };
        if (line is null) return new SaveError.NotFound();

        var ids = request.AchievementIds;
        if (ids is null || ids.Distinct().Count() != ids.Length || ids.Length != 0
            && ids.Length != await dbContext.Achievements.CountAsync(x => x.ContextId == contextId
                                                                          && ((IEnumerable<AchievementId>)ids).Contains(
                                                                              x.Id),
                token))
            return new SaveError.ValidationFailure("achievementIds", "Select distinct achievements from this context.");

        if (lineId is null) dbContext.AchievementLines.Add(line);
        if (line.SyncLegacyCheckpoints && (line.Name != request.Name || !line.Checkpoints.OrderBy(x => x.Position)
                .Select(x => x.AchievementId).SequenceEqual(ids)))
            line.SyncLegacyCheckpoints = false;

        line.Name = request.Name;
        SetCheckpoints(dbContext, line, ids);
        await dbContext.SaveChangesAsync(token);
        return line.Map();
    }

    internal static void SetCheckpoints(ServerDbContext dbContext, AchievementLine line,
                                        IReadOnlyList<AchievementId> ids)
    {
        var checkpoints = line.Checkpoints.ToDictionary(x => x.AchievementId);
        for (var position = 0; position < ids.Count; position++)
            if (checkpoints.Remove(ids[position], out var checkpoint))
                checkpoint.Position = position;
            else
                line.Checkpoints.Add(new AchievementLineCheckpoint
                {
                    ContextId = line.ContextId, AchievementId = ids[position], Position = position
                });

        dbContext.AchievementLineCheckpoints.RemoveRange(checkpoints.Values);
    }

    public Task<DeletionResult> DeleteAsync(ContextId contextId, AchievementLineId lineId, CancellationToken token)
        => achievements.WithContextLockAsync(contextId, (service: this, contextId, lineId),
            static (state, token) => state.service.DeleteUnderLockAsync(state.contextId, state.lineId, token), token);

    private async Task<DeletionResult> DeleteUnderLockAsync(ContextId contextId, AchievementLineId lineId,
                                                            CancellationToken token)
    {
        var line = dbContext.AchievementLines.Where(x => x.ContextId == contextId && x.Id == lineId);
        if (!await line.AnyAsync(token)) return new DeletionResult.NotFound();

        var references = await dbContext.ContextProfileItems.Where(x => x.ContextId == contextId && x.LineId == lineId)
            .Select(x => new DeletionReference.DefaultProfileItem(x.Position)).ToArrayAsync(token);
        if (references.Length > 0)
            return new DeletionResult.Blocked(AchievementDeletionConflict.LineInUse, references);

        await dbContext.MemberProfileItems.Where(x => x.ContextId == contextId && x.LineId == lineId)
            .ExecuteDeleteAsync(token);
        await line.ExecuteDeleteAsync(token);
        return new DeletionResult.Deleted();
    }
}