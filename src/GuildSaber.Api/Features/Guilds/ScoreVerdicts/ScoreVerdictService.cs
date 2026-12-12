using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.ScoreVerdicts;
using GuildSaber.Database.Models.Server.Scores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Guilds.ScoreVerdicts;

public sealed class ScoreVerdictService(
    ServerDbContext dbContext,
    TimeProvider timeProvider,
    IBackgroundTaskQueue queue,
    IServiceScopeFactory scopeFactory)
{
    public enum WriteError { ScoreNotRankedInGuild, VerdictAlreadyExists, VerdictNotFound }
    public enum WriteOutcome { Created, Updated, Removed, Unchanged }

    public Task<Result<WriteOutcome, WriteError>> SetAsync(
        GuildId guildId, ScoreId scoreId, ScoreVerdictDecision decision, bool createOnly, CancellationToken token)
        => ChangeAsync(guildId, scoreId, decision, createOnly, token);

    public async Task<bool> RemoveAsync(GuildId guildId, ScoreId scoreId, CancellationToken token)
        => (await ChangeAsync(guildId, scoreId, null, false, token)).IsSuccess;

    private async Task<Result<WriteOutcome, WriteError>> ChangeAsync(
        GuildId guildId, ScoreId scoreId, ScoreVerdictDecision? decision, bool createOnly, CancellationToken token)
    {
        var result = await dbContext.Database
            .CreateExecutionStrategy()
            .ExecuteAsync((service: this, guildId, scoreId, decision, createOnly),
                static (state, token) => state.service.WriteAsync(
                    state.guildId, state.scoreId, state.decision, state.createOnly, token), token);

        if (result.IsSuccess && result.Value != WriteOutcome.Unchanged)
        {
            // Bulk imports already occupy the heavy worker that curve refreshes may need.
            if (HeavyQueueProcessingService.IsProcessingWorkItem)
                await RecalculateAsync(guildId, scoreId, token);
            else
                await queue.QueueBackgroundWorkItemAsync(workerToken
                    => RecalculateAsync(guildId, scoreId, workerToken));
        }

        return result;
    }

    private async Task<Result<WriteOutcome, WriteError>> WriteAsync(
        GuildId guildId, ScoreId scoreId, ScoreVerdictDecision? decision, bool createOnly, CancellationToken token)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(token);

        // Serialize competing moderation writes even before the first verdict exists.
        const string lockScore =
            $$"""SELECT 1 FROM "{{nameof(ServerDbContext.Scores)}}" WHERE "{{nameof(AbstractScore.Id)}}" = {0} FOR NO KEY UPDATE""";
        await dbContext.Database.ExecuteSqlRawAsync(lockScore, [scoreId.Value], token);

        var verdicts = dbContext.GuildScoreVerdicts
            .Where(x => x.GuildId == guildId && x.ScoreId == scoreId);
        if (decision is null)
        {
            if (await verdicts.ExecuteDeleteAsync(token) == 0)
                return Failure<WriteOutcome, WriteError>(WriteError.VerdictNotFound);

            await transaction.CommitAsync(token);
            return Success<WriteOutcome, WriteError>(WriteOutcome.Removed);
        }

        var previous = await verdicts
            .Select(x => (ScoreVerdictDecision?)x.Decision)
            .SingleOrDefaultAsync(token);
        if (previous.HasValue && createOnly)
            return Failure<WriteOutcome, WriteError>(WriteError.VerdictAlreadyExists);
        if (previous == decision)
            return Success<WriteOutcome, WriteError>(WriteOutcome.Unchanged);

        var now = timeProvider.GetUtcNow();
        if (previous.HasValue)
        {
            await verdicts.ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Decision, decision.Value)
                .SetProperty(x => x.DecidedAt, now), token);
        }
        else
        {
            var members = dbContext.Members
                .Where(MemberService.ActiveMember)
                .Where(x => x.GuildId == guildId)
                .Select(x => x.PlayerId);
            var rankedDifficulties = dbContext.RankedMaps
                .Where(x => x.GuildId == guildId)
                .SelectMany(x => x.MapVersions)
                .Select(x => x.SongDifficultyId);

            if (!await dbContext.Scores
                    .Where(x => x.Id == scoreId)
                    .Where(x => members.Contains(x.PlayerId) && rankedDifficulties.Contains(x.SongDifficultyId))
                    .AnyAsync(token))
                return Failure<WriteOutcome, WriteError>(WriteError.ScoreNotRankedInGuild);

            var entry = dbContext.GuildScoreVerdicts.Add(new GuildScoreVerdict
            {
                GuildId = guildId,
                ScoreId = scoreId,
                Decision = decision.Value,
                DecidedAt = now
            });

            try
            {
                await dbContext.SaveChangesAsync(token);
            }
            finally
            {
                entry.State = EntityState.Detached;
            }
        }

        await transaction.CommitAsync(token);
        return Success<WriteOutcome, WriteError>(previous.HasValue ? WriteOutcome.Updated : WriteOutcome.Created);
    }

    private async ValueTask RecalculateAsync(GuildId guildId, ScoreId scoreId, CancellationToken token)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var score = await services.GetRequiredService<ServerDbContext>().Scores
            .SingleOrDefaultAsync(x => x.Id == scoreId, token);
        if (score is null) return;

        var result = await services.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .RecalculateAsync(score, guildId, token);

        foreach (var context in result.ImpactedContextsWithPoints)
        {
            await services.GetRequiredService<MemberPointStatsPipeline>().ExecuteAsync(score.PlayerId, context, token);
            await services.GetRequiredService<MemberAchievementStatsPipeline>()
                .ExecuteAsync(score.PlayerId, guildId, context.Id, token);
        }
    }
}