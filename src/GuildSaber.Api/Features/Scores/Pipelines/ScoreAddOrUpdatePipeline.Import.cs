using System.Linq.Expressions;
using GuildSaber.Api.Features.Players;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using StatisticsRetry = GuildSaber.Database.Models.Server.Scores.BeatLeaderScore.EStatisticsRetry;

namespace GuildSaber.Api.Features.Scores.Pipelines;

public sealed partial class ScoreAddOrUpdatePipeline
{
    private static readonly TimeSpan _beatLeaderMatchWindow = TimeSpan.FromSeconds(2);

    // Both lookup paths need the old benchmark inputs and provider state, without the statistics graphs.
    private static readonly Expression<Func<BeatLeaderScore, StoredBeatLeaderScore>> _storedBeatLeaderScore =
        score => new StoredBeatLeaderScore(
            score.Id, score.SongDifficultyId, score.BaseScore,
            score.Statistics == null ? null : score.Statistics.WinTracker.IsWin,
            score.SetAt, score.BeatLeaderScoreId, score.StatisticsRetry);

    private static readonly Expression<Func<ScoreSaberScore, StoredScoreSaberScore>> _storedScoreSaberScore =
        score => new StoredScoreSaberScore(
            score.Id, score.SongDifficultyId, score.BaseScore,
            score.Statistics == null ? null : score.Statistics.WinTracker.IsWin,
            score.ScoreSaberScoreId, score.Statistics != null && score.Statistics.WinTracker.PauseStatistics != null,
            score.HasReplay);

    // An uploaded BeatLeader play may not have a leaderboard score ID yet.
    private static readonly Func<ServerDbContext, PlayerId, SongDifficultyId, DateTimeOffset?, DateTimeOffset?,
        BaseScore, CancellationToken, Task<StoredBeatLeaderScore?>> _findExistingBeatLeaderScoreQuery =
        EF.CompileAsyncQuery((
                ServerDbContext dbContext, PlayerId playerId, SongDifficultyId songDifficultyId,
                DateTimeOffset? start, DateTimeOffset? end, BaseScore baseScore, CancellationToken token)
            => dbContext.BeatLeaderScores
                .Where(x => x.PlayerId == playerId
                            && x.SongDifficultyId == songDifficultyId
                            && (start == null || x.SetAt > start)
                            && (end == null || x.SetAt < end)
                            && x.BaseScore == baseScore)
                .Select(_storedBeatLeaderScore)
                .FirstOrDefault());

    private static readonly Func<ServerDbContext, PlayerId, SongDifficultyId, ScoreSaberScoreId,
        CancellationToken, Task<StoredScoreSaberScore?>> _findExistingScoreSaberScoreQuery = EF.CompileAsyncQuery((
            ServerDbContext dbContext, PlayerId playerId, SongDifficultyId songDifficultyId,
            ScoreSaberScoreId scoreId, CancellationToken token)
        => dbContext.ScoreSaberScores
            .Where(x => x.PlayerId == playerId
                        && x.SongDifficultyId == songDifficultyId
                        && x.ScoreSaberScoreId == scoreId)
            .Select(_storedScoreSaberScore)
            .FirstOrDefault());

    internal Task<PipelineResult?> ImportAsync(
        AbstractScore score, PlatformAccountId platformId, CancellationToken token)
        => ImportAsync([score], platformId, false, token);

    internal async Task ImportLiveAsync(AbstractScore score, PlatformAccountId platformId, CancellationToken token)
    {
        if (await ImportAsync(score, platformId, token) is not { } result) return;

        foreach (var context in result.RankedContexts)
            await members.RefreshAsync(score.PlayerId, context, token);
    }

    /// <summary>Import consecutive, distinct plays from a single player's account.</summary>
    internal async Task<PipelineResult?> ImportAsync(
        IReadOnlyList<AbstractScore> scores, PlatformAccountId platformId, bool deferRanks, CancellationToken token)
    {
        if (scores.Count == 0
            || scores.Any(s => s.PlayerId != scores[0].PlayerId || s.GetType() != scores[0].GetType()))
            throw new ArgumentException("Expected scores from one player and provider.", nameof(scores));

        var playerId = scores[0].PlayerId;
        var difficulties = scores
            .Select(s => s.SongDifficultyId)
            .Distinct()
            .ToArray();
        var original = scores
            .Select(s => (s.Id, Retry: (s as BeatLeaderScore)?.StatisticsRetry))
            .ToArray();
        var previous = new Dictionary<ScoreId, StoredScore>();
        var saved = await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (dbContext, playerId, scores, difficulties, platformId, original, previous), static async (state, token) =>
            {
                var db = state.dbContext;

                // A failed attempt can assign generated IDs or advance statistics retry state.
                db.ChangeTracker.Clear();
                for (var i = 0; i < state.scores.Count; i++)
                {
                    var score = state.scores[i];

                    score.Id = state.original[i].Id;
                    if (score is BeatLeaderScore beatLeader) beatLeader.StatisticsRetry = state.original[i].Retry;
                }

                await using var transaction = await db.Database.BeginTransactionAsync(token);
                var player = db.LockedPlayerForImport(state.playerId, state.scores);

                if (!await player.OwnsPlatformAsync(state.platformId, token)) return false;

                try
                {
                    await SaveScoresAsync(state.scores, state.difficulties, db, state.previous, token);
                    await transaction.CommitAsync(token);

                    return true;
                }
                finally
                {
                    // Neither a retry nor a later map refresh may save plays outside the ownership check.
                    db.ChangeTracker.Clear();
                }
            }, token);

        if (!saved) return null;

        return await RankScoresAsync(playerId, difficulties, previous, null,
            deferRanks ? ERankingMode.DeferRanks : ERankingMode.Inline, token);
    }

    private static async Task SaveScoresAsync(
        IReadOnlyList<AbstractScore> scores, SongDifficultyId[] difficulties, ServerDbContext db,
        Dictionary<ScoreId, StoredScore> previous, CancellationToken token)
    {
        var existing = await FindExistingScoresAsync(scores, difficulties, db, token);

        foreach (var score in scores)
        {
            if (existing(score) is not { } old)
            {
                db.Scores.Add(score);
                continue;
            }

            // Keep the original benchmark inputs if a commit acknowledgement was lost.
            previous.TryAdd(old.Id, old);
            if (score is BeatLeaderScore beatLeader)
                await UpdateAsync(beatLeader, (StoredBeatLeaderScore)old, db, token);
            else
                await UpdateAsync((ScoreSaberScore)score, (StoredScoreSaberScore)old, db, token);
        }

        await db.SaveChangesAsync(token);
    }

    private static async Task<Func<AbstractScore, StoredScore?>> FindExistingScoresAsync(
        IReadOnlyList<AbstractScore> scores, SongDifficultyId[] difficulties, ServerDbContext db,
        CancellationToken token)
    {
        var first = scores[0];
        var playerId = first.PlayerId;
        var (start, end) = first is BeatLeaderScore ? BeatLeaderTimeRange(scores) : default;

        if (scores.Count == 1)
        {
            StoredScore? stored = first switch
            {
                BeatLeaderScore => await _findExistingBeatLeaderScoreQuery(db, playerId,
                    first.SongDifficultyId, start, end, first.BaseScore, token),
                ScoreSaberScore ss => await _findExistingScoreSaberScoreQuery(db, playerId,
                    first.SongDifficultyId, ss.ScoreSaberScoreId, token),
                _ => throw new ArgumentOutOfRangeException(nameof(scores))
            };

            return _ => stored;
        }

        if (first is ScoreSaberScore)
        {
            var ids = scores
                .Cast<ScoreSaberScore>()
                .Select(s => s.ScoreSaberScoreId)
                .ToArray();
            var known = await db.ScoreSaberScores
                .Where(s => s.PlayerId == playerId
                            && ((IEnumerable<SongDifficultyId>)difficulties).Contains(s.SongDifficultyId)
                            && ((IEnumerable<ScoreSaberScoreId>)ids).Contains(s.ScoreSaberScoreId))
                .Select(_storedScoreSaberScore)
                .ToArrayAsync(token);
            var byId = known.ToLookup(s => (s.SongDifficultyId, s.ScoreSaberScoreId));

            return s => byId[(s.SongDifficultyId, ((ScoreSaberScore)s).ScoreSaberScoreId)].FirstOrDefault();
        }

        var values = scores
            .Select(s => s.BaseScore)
            .Distinct()
            .ToArray();
        var plays = await db.BeatLeaderScores
            .Where(s => s.PlayerId == playerId
                        && ((IEnumerable<SongDifficultyId>)difficulties).Contains(s.SongDifficultyId)
                        && ((IEnumerable<BaseScore>)values).Contains(s.BaseScore)
                        && (start == null || s.SetAt > start)
                        && (end == null || s.SetAt < end))
            .Select(_storedBeatLeaderScore)
            .ToArrayAsync(token);
        var byScore = plays.ToLookup(s => (s.SongDifficultyId, s.BaseScore));

        return s => byScore[(s.SongDifficultyId, s.BaseScore)].FirstOrDefault(old =>
            (old.SetAt - s.SetAt).Duration() < _beatLeaderMatchWindow);
    }

    private static (DateTimeOffset? Start, DateTimeOffset? End) BeatLeaderTimeRange(IReadOnlyList<AbstractScore> scores)
    {
        var earliest = scores.Count == 1 ? scores[0].SetAt : scores.Min(s => s.SetAt);
        var latest = scores.Count == 1 ? scores[0].SetAt : scores.Max(s => s.SetAt);

        // A representable Unix timestamp can be closer to either boundary than the matching window.
        return (earliest >= DateTimeOffset.MinValue + _beatLeaderMatchWindow ? earliest - _beatLeaderMatchWindow : null,
            latest <= DateTimeOffset.MaxValue - _beatLeaderMatchWindow ? latest + _beatLeaderMatchWindow : null);
    }

    private static async Task UpdateAsync(
        BeatLeaderScore score, StoredBeatLeaderScore oldScore, ServerDbContext dbContext, CancellationToken token)
    {
        /* It was already there, but the incoming score has no scoreId, there is no need to update the score.
         * It might just be a full score recalculation/refresh (no need to update). */
        if (score.BeatLeaderScoreId is null)
            return;

        /* The score seems to be the exact same, no need to update.
         * It might just be a full score recalculation/refresh (no need to update).
         * PS: This also fixes .ScoreStatistics null causing .Discriminator changed crash. */
        if (score.Id == oldScore.Id && score.BeatLeaderScoreId == oldScore.BeatLeaderScoreId)
            return;

        score.Id = oldScore.Id;
        var entry = dbContext.BeatLeaderScores.Update(score);

        // The live worker may have stored statistics since our lookup. Leave those columns alone on a refetch.
        if (oldScore.BeatLeaderScoreId is null || score.BeatLeaderScoreId == oldScore.BeatLeaderScoreId)
        {
            if (score.Statistics is null)
                entry.ComplexProperty(x => x.Statistics).IsModified = false;

            // Only the repair job can acknowledge outstanding ranking work for this play.
            if (oldScore.StatisticsRetry == StatisticsRetry.Download && score.Statistics is not null)
            {
                score.StatisticsRetry = StatisticsRetry.Recalculate;
            }
            else if (score.StatisticsRetry is null || oldScore.StatisticsRetry is not null)
            {
                entry.Property(x => x.StatisticsRetry).IsModified = false;
                if (oldScore.StatisticsRetry == StatisticsRetry.Download && score.StatisticsRetry is null)
                    // A confirmed 404 finishes the download. A repair that already advanced to ranking still owns its work.
                    await dbContext.BeatLeaderScores
                        .Where(x => x.Id == score.Id
                                    && x.BeatLeaderScoreId == score.BeatLeaderScoreId
                                    && x.StatisticsRetry == StatisticsRetry.Download)
                        .ExecuteUpdateAsync(
                            setters => setters.SetProperty(x => x.StatisticsRetry, (StatisticsRetry?)null), token);
            }
        }
    }

    private static async Task UpdateAsync(
        ScoreSaberScore score, StoredScoreSaberScore oldScore, ServerDbContext dbContext, CancellationToken token)
    {
        // A later import can return the same play with less complete statistics.
        if (score.Id == oldScore.Id
            || score.Statistics is null
            || (score.Statistics.WinTracker.PauseStatistics is null && oldScore.HasPauseStatistics))
        {
            if (score.HasReplay && !oldScore.HasReplay)
                await dbContext.ScoreSaberScores
                    .Where(x => x.Id == oldScore.Id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.HasReplay, true), token);

            return;
        }

        score.Id = oldScore.Id;
        score.HasReplay |= oldScore.HasReplay;

        dbContext.ScoreSaberScores.Update(score);
    }

    private abstract record StoredScore(
        ScoreId Id,
        SongDifficultyId SongDifficultyId,
        BaseScore BaseScore,
        bool? IsWin);

    private sealed record StoredBeatLeaderScore(
        ScoreId Id,
        SongDifficultyId SongDifficultyId,
        BaseScore BaseScore,
        bool? IsWin,
        DateTimeOffset SetAt,
        BeatLeaderScoreId? BeatLeaderScoreId,
        StatisticsRetry? StatisticsRetry)
        : StoredScore(Id, SongDifficultyId, BaseScore, IsWin);

    private sealed record StoredScoreSaberScore(
        ScoreId Id,
        SongDifficultyId SongDifficultyId,
        BaseScore BaseScore,
        bool? IsWin,
        ScoreSaberScoreId ScoreSaberScoreId,
        bool HasPauseStatistics,
        bool HasReplay)
        : StoredScore(Id, SongDifficultyId, BaseScore, IsWin);
}