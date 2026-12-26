using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.Services.BeatLeader.Models;
using GuildSaber.Common.Services.BeatLeader.Models.Responses;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Models;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Mappers.BeatLeader;
using GuildSaber.Database.Models.Mappers.ScoreSaber;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Scores;
using Microsoft.EntityFrameworkCore;
using ScoreStatistics = GuildSaber.Common.Services.BeatLeader.Models.Responses.ScoreStatistics;

namespace GuildSaber.Api.Features.Players.Pipelines;

public sealed class PlayerScoresPipeline(
    ServerDbContext dbContext,
    PlatformPlayerLookup players,
    BeatLeaderApi beatLeaderApi,
    ScoreSaberApi scoreSaberApi,
    HmdResolverService hmdResolver,
    ControllerResolverService controllerResolver,
    ScoreAddOrUpdatePipeline addOrUpdatePipeline,
    MemberPointStatsPipeline memberPointStatsPipeline,
    MemberAchievementStatsPipeline memberAchievementStatsPipeline,
    ILogger<PlayerScoresPipeline> logger)
{
    private const int ScoreBatchSize = 128;
    private const int ContextBatchSize = 128;
    private const int MaxConcurrentStatisticsRequests = 10;

    public async Task RecalculatePlayerScoresAsync(PlayerId playerId, CancellationToken token)
    {
        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Recalculating scores for player {PlayerId}", playerId);

        // Caches might not reflect latest changes, so we clear them first.
        await addOrUpdatePipeline.ClearPlayerCacheAsync(playerId, token);

        var count = 0;
        var after = default(SongDifficultyId);

        while (true)
        {
            // Ranking reloads all plays for every version, including unselected attempts.
            var boundary = after;
            var difficulties = await dbContext.Scores
                .Where(s => s.PlayerId == playerId && s.SongDifficultyId > boundary)
                .Select(s => s.SongDifficultyId)
                .Distinct()
                .OrderBy(id => id)
                .Take(ScoreBatchSize)
                .ToArrayAsync(token);

            if (difficulties.Length == 0) break;

            await addOrUpdatePipeline.RecalculateAsync(playerId, difficulties, token);
            count += difficulties.Length;
            if (difficulties.Length < ScoreBatchSize) break;
            after = difficulties[^1];
        }

        // Include memberships without plays or points. XP thresholds can be earned even without a pass.
        var afterContext = default(ContextId);

        while (true)
        {
            var boundary = afterContext;
            var contexts = await dbContext.Contexts
                .Where(x => x.Id > boundary && x.ContextMembers.Any(member => member.PlayerId == playerId))
                .OrderBy(x => x.Id)
                .Take(ContextBatchSize)
                .Include(x => x.Points)
                .ToArrayAsync(token);

            await RefreshMemberStatsAsync(playerId, contexts, token);
            if (contexts.Length < ContextBatchSize) break;
            afterContext = contexts[^1].Id;
        }

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Recalculated scores on {Count} difficulties for player {PlayerId}", count, playerId);
    }

    public async Task ImportBeatLeaderScoresAsync(PlayerId playerId, BeatLeaderId beatLeaderId, CancellationToken token)
    {
        if (await players.FindByPlatformAsync(dbContext, beatLeaderId.PlatformAccountId, token) != playerId) return;

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Importing BeatLeader scores for player {PlayerId}", playerId);

        var count = await ImportHistoryAsync(playerId, beatLeaderId.PlatformAccountId, Plays(), token);

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Completed importing {count} BeatLeader scores for player {PlayerId}", count,
                playerId);

        async IAsyncEnumerable<(AbstractScore, PlatformAccountId)> Plays()
        {
            await foreach (var match in FetchBeatLeaderScoreStatisticsAsync(playerId, beatLeaderId, token))
            {
                var score = await match.Score.MapAsync(playerId, match.DifficultyId, match.Statistics,
                    hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token);

                yield return (score, match.Score.PlayerId.PlatformAccountId);
            }
        }
    }

    private async IAsyncEnumerable<BeatLeaderScoreWithStatistics> FetchBeatLeaderScoreStatisticsAsync(
        PlayerId playerId, BeatLeaderId beatLeaderId, [EnumeratorCancellation] CancellationToken token)
    {
        var request = new BeatLeaderApi.PaginatedRequestOptions<ScoresSortBy>
        {
            Page = 1,
            PageSize = 100,
            MaxPage = int.MaxValue,
            SortBy = ScoresSortBy.Date,
            Order = Order.Asc
        };

        using var downloads = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = new List<(SongDifficultyId DifficultyId, Task<BeatLeaderScoreWithStatistics> Download)>(
            MaxConcurrentStatisticsRequests);

        try
        {
            string? pageError = null;
            await foreach (var page in beatLeaderApi.GetPlayerScoresAsyncEnumerable(beatLeaderId, request, token))
            {
                if (!page.TryGetValue(out var pageScores, out var error))
                {
                    pageError = error;
                    break;
                }

                if (pageScores is not { Length: > 0 }) break;

                var leaderboardIds = pageScores
                    .Select(score => score.LeaderboardId)
                    .ToArray();
                var difficulties = await dbContext.SongDifficulties
                    .Where(x => x.BLLeaderboardId.HasValue
                                && ((IEnumerable<BLLeaderboardId>)leaderboardIds).Contains(x.BLLeaderboardId.Value))
                    .GroupBy(x => x.BLLeaderboardId!.Value)
                    .Select(group => new { LeaderboardId = group.Key, DifficultyId = group.Min(x => x.Id) })
                    .ToDictionaryAsync(x => x.LeaderboardId, x => x.DifficultyId, token);

                foreach (var score in pageScores)
                {
                    if (!difficulties.TryGetValue(score.LeaderboardId, out var difficultyId)) continue;

                    var platformId = score.PlayerId.PlatformAccountId;

                    if (score.PlayerId != beatLeaderId
                        && await players.FindByPlatformAsync(dbContext, platformId, token) != playerId)
                        continue;

                    pending.Add((difficultyId, FetchStatisticsAsync(score, difficultyId, downloads.Token)));
                    if (pending.Count == MaxConcurrentStatisticsRequests)
                        yield return await TakeNextAsync();
                }

                while (pending
                       .DistinctBy(x => x.DifficultyId)
                       .Any(x => x.Download.IsCompleted))
                    yield return await TakeNextAsync();
            }

            while (pending.Count > 0)
                yield return await TakeNextAsync();

            if (pageError is not null) throw new ErrorException(pageError);
        }
        finally
        {
            if (pending.Count > 0)
            {
                await downloads.CancelAsync();
                // Observe outstanding requests without replacing the failure that stopped the import.
                await Task.WhenAll(pending.Select(x => (Task)x.Download))
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        async Task<BeatLeaderScoreWithStatistics> FetchStatisticsAsync(
            ScoreResponse score, SongDifficultyId difficultyId, CancellationToken downloadToken)
            => new BeatLeaderScoreWithStatistics(score, difficultyId,
                await beatLeaderApi.FetchStatisticsForImportAsync(score.Id, logger, downloadToken));

        async Task<BeatLeaderScoreWithStatistics> TakeNextAsync()
        {
            // Only the earliest outstanding score for each difficulty may enter ranking.
            var completed = await Task.WhenAny(pending
                .DistinctBy(x => x.DifficultyId)
                .Select(x => x.Download));

            pending.RemoveAt(pending.FindIndex(x => x.Download == completed));
            return await completed;
        }
    }

    public async Task ImportScoreSaberScoresAsync(PlayerId playerId, ScoreSaberId scoreSaberId, CancellationToken token)
    {
        if (await players.FindByPlatformAsync(dbContext, scoreSaberId.PlatformAccountId, token) != playerId) return;

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Importing ScoreSaber scores for player {PlayerId}", playerId);

        var count = await ImportHistoryAsync(playerId, scoreSaberId.PlatformAccountId, Plays(), token);

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Completed importing {count} ScoreSaber scores for player {PlayerId}", count,
                playerId);

        async IAsyncEnumerable<(AbstractScore, PlatformAccountId)> Plays()
        {
            await foreach (var (score, difficultyId, statistics) in FetchScoreSaberScoresAsync(
                               playerId, scoreSaberId, token))
            {
                var play = await score.MapAsync(playerId, difficultyId, statistics,
                    hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token);

                yield return (play, score.Player.Id.PlatformAccountId);
            }
        }
    }

    private async Task<int> ImportHistoryAsync(
        PlayerId playerId, PlatformAccountId account, IAsyncEnumerable<(AbstractScore, PlatformAccountId)> plays,
        CancellationToken token)
    {
        var count = 0;
        var contexts = new Dictionary<ContextId, Context>();
        var batch = new List<AbstractScore>(ScoreBatchSize);
        var platform = account;

        try
        {
            await foreach (var (score, id) in plays.WithCancellation(token))
            {
                // A repeated play must see the previous write. A different account needs its own ownership check.
                var flush = batch.Count > 0
                            && (id != platform || batch.Any(earlier => CanMatchSamePlay(earlier, score)));

                if (flush && !await FlushAsync(platform)) break;

                platform = id;
                batch.Add(score);
                if (batch.Count == ScoreBatchSize && !await FlushAsync(platform)) break;
            }

            await FlushAsync(platform);
        }
        catch (Exception error) when (batch.Count > 0
                                      && error is not OperationCanceledException
                                      && !token.IsCancellationRequested)
        {
            // Keep earlier plays if downloading a page or mapping a later play failed.
            await FlushAsync(platform);
            throw;
        }
        finally
        {
            if (!token.IsCancellationRequested)
                await RefreshMemberStatsAsync(playerId, contexts.Values, token);
        }

        return count;

        async Task<bool> FlushAsync(PlatformAccountId batchOwner)
        {
            if (batch.Count == 0) return true;

            // Detach before importing so a scoring error cannot replay the failing batch.
            var pending = batch;

            batch = new List<AbstractScore>(ScoreBatchSize);
            var result = await addOrUpdatePipeline.ImportAsync(pending, batchOwner, token);

            if (result is null) return batchOwner != account;

            count += pending.Count;
            foreach (var context in result.Value.ImpactedContextsWithPoints)
                if (!contexts.ContainsKey(context.Id))
                    contexts.Add(context.Id, context);

            return true;
        }

        static bool CanMatchSamePlay(AbstractScore first, AbstractScore second)
            => first.SongDifficultyId == second.SongDifficultyId && (first, second) switch
            {
                (BeatLeaderScore, BeatLeaderScore) => first.BaseScore == second.BaseScore,
                (ScoreSaberScore a, ScoreSaberScore b) => a.ScoreSaberScoreId == b.ScoreSaberScoreId,
                _ => false
            };
    }

    private async IAsyncEnumerable<(Score Score, SongDifficultyId DifficultyId, ScoreStats? Statistics)>
        FetchScoreSaberScoresAsync(PlayerId playerId, ScoreSaberId scoreSaberId,
            [EnumeratorCancellation] CancellationToken token)
    {
        var request = new ScoreSaberApi.PaginatedRequestOptions<PlayerScoresSortBy>
        {
            Page = 1,
            PageSize = 100,
            MaxPage = int.MaxValue,
            SortBy = PlayerScoresSortBy.Recent
        };

        await foreach (var page in scoreSaberApi.GetPlayerScores(scoreSaberId, request, token))
        {
            if (!page.TryGetValue(out var scores, out var error)) throw new ErrorException(error);
            if (scores is not { Length: > 0 }) yield break;

            var clears = new List<PlayerScore>(scores.Length);

            foreach (var play in scores)
            {
                if (play.Score.PlayOutcome != PlayOutcome.Clear) continue;

                var id = play.Score.Player.Id;

                if (id == scoreSaberId
                    || await players.FindByPlatformAsync(dbContext, id.PlatformAccountId, token) == playerId)
                    clears.Add(play);
            }

            var difficulties = await ResolveSongDifficultyIdsAsync(clears, dbContext, token);

            if (difficulties.Count == 0) continue;

            var difficultyIds = difficulties.Values.ToArray();
            var known = await dbContext.ScoreSaberScores
                .Where(x => x.PlayerId == playerId
                            && ((IEnumerable<SongDifficultyId>)difficultyIds).Contains(x.SongDifficultyId))
                .WithPauseStatisticsAsync(clears.Select(x => x.Score.Id), token);

            // Only overlap HTTP requests. WhenAll preserves provider order for repeated plays.
            var resolved = clears.Where(x => difficulties.ContainsKey(x.Leaderboard.Id));

            foreach (var batch in resolved.Chunk(MaxConcurrentStatisticsRequests))
            {
                var downloads = batch.Select(async play =>
                {
                    var (score, leaderboard) = play;
                    var difficultyId = difficulties[leaderboard.Id];
                    var statistics = known.Contains((playerId, difficultyId, score.Id))
                        ? null
                        : await scoreSaberApi.FetchStatisticsForImportAsync(score.Id, logger, token);

                    return (score, difficultyId, statistics);
                });

                foreach (var play in await Task.WhenAll(downloads))
                    yield return play;
            }
        }
    }

    private async Task RefreshMemberStatsAsync(PlayerId playerId, IEnumerable<Context> contexts,
                                               CancellationToken token)
    {
        foreach (var context in contexts)
        {
            await memberPointStatsPipeline.ExecuteAsync(playerId, context, token);
            await memberAchievementStatsPipeline.ExecuteAsync(playerId, context.GuildId, context.Id, token);
        }
    }

    internal static async Task<Dictionary<SSLeaderboardId, SongDifficultyId>> ResolveSongDifficultyIdsAsync(
        IReadOnlyList<PlayerScore> scores, ServerDbContext dbContext, CancellationToken token)
    {
        if (scores.Count == 0) return [];

        var leaderboards = scores
            .Select(x => x.Leaderboard)
            .DistinctBy(x => x.Id)
            .ToArray();
        var leaderboardIds = leaderboards
            .Select(x => x.Id)
            .ToArray();
        var resolved = await dbContext.SongDifficulties
            .Where(x => x.SSLeaderboardId.HasValue
                        && ((IEnumerable<SSLeaderboardId>)leaderboardIds).Contains(x.SSLeaderboardId.Value))
            .GroupBy(x => x.SSLeaderboardId!.Value)
            .Select(group => new { LeaderboardId = group.Key, DifficultyId = group.Min(x => x.Id) })
            .ToDictionaryAsync(x => x.LeaderboardId, x => x.DifficultyId, token);

        if (resolved.Count == leaderboards.Length) return resolved;

        var missing = leaderboards
            .Where(x => !resolved.ContainsKey(x.Id) && SongHash.TryParse(x.Map.Hash, out _))
            .ToArray();

        if (missing.Length == 0) return resolved;

        var hashes = missing
            .Select(x => x.Map.Hash.ToUpperInvariant())
            .Distinct()
            .ToArray();
        var candidates = await dbContext.SongDifficulties
            .Where(x => ((IEnumerable<string>)hashes).Contains(((string)x.Song.Hash).ToUpper()))
            .Select(x => new { x.Song.Hash, x.Difficulty, GameMode = x.GameMode.Name, x.Id, x.SSLeaderboardId })
            .ToArrayAsync(token);
        var byHash = candidates.ToLookup(x => x.Hash, StringComparer.OrdinalIgnoreCase);

        foreach (var leaderboard in missing)
        {
            var matches = byHash[leaderboard.Map.Hash]
                .Where(x => x.Difficulty == leaderboard.Difficulty.EDifficulty
                            && MatchesGameMode(x.GameMode, leaderboard.Difficulty.GameMode))
                .Take(2)
                .ToArray();

            if (matches is not [var match]) continue;

            if (match.SSLeaderboardId == leaderboard.Id
                || (match.SSLeaderboardId is null
                    && await TryLinkLeaderboardAsync(match.Id, leaderboard.Id, dbContext, token)))
                resolved.Add(leaderboard.Id, match.Id);
        }

        return resolved;
    }

    /// <summary>Resolves a ScoreSaber score's difficulty, learning its leaderboard ID when it was previously unavailable.</summary>
    public static Task<Maybe<SongDifficultyId>> ResolveSongDifficultyIdAsync(
        Leaderboard leaderboard, ServerDbContext dbContext, CancellationToken token)
        => ResolveSongDifficultyIdAsync(leaderboard.Id, leaderboard.Map.Hash, leaderboard.Difficulty.EDifficulty,
            leaderboard.Difficulty.GameMode, dbContext, token);

    internal static async Task<Maybe<SongDifficultyId>> ResolveSongDifficultyIdAsync(
        SSLeaderboardId leaderboardId, string songHash, EDifficulty difficulty, SSGameMode gameMode,
        ServerDbContext dbContext, CancellationToken token)
    {
        if ((await GetSongDifficultyIdAsync(leaderboardId, dbContext, token)).TryGetValue(out var difficultyId))
            return From(difficultyId);

        // ScoreSaber also sends OST identifiers, which are not BeatSaver song hashes.
        if (!SongHash.TryCreate(songHash).TryGetValue(out var hash))
            return None;

        var candidates = await dbContext.Songs
            .Where(song => EF.Functions.ILike(song.Hash, hash))
            .SelectMany(song => song.SongDifficulties)
            .Where(songDifficulty => songDifficulty.Difficulty == difficulty)
            .Select(songDifficulty => new { songDifficulty.Id, GameMode = songDifficulty.GameMode.Name })
            .ToArrayAsync(token);

        var matches = candidates
            .Where(candidate => MatchesGameMode(candidate.GameMode, gameMode))
            .Take(2)
            .ToArray();

        return matches is [var match] && await TryLinkLeaderboardAsync(match.Id, leaderboardId, dbContext, token)
            ? From(match.Id)
            : None;
    }

    private static bool MatchesGameMode(string name, SSGameMode gameMode)
        => SSGameMode.TryCreate(name).TryGetValue(out var mode)
           && string.Equals(mode, gameMode, StringComparison.OrdinalIgnoreCase);

    private static async Task<bool> TryLinkLeaderboardAsync(
        SongDifficultyId difficultyId, SSLeaderboardId leaderboardId, ServerDbContext dbContext,
        CancellationToken token)
    {
        var songDifficulties = dbContext.SongDifficulties.Where(x => x.Id == difficultyId);
        var updatedCount = await songDifficulties
            .Where(x => x.SSLeaderboardId == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SSLeaderboardId, leaderboardId), token);

        // Another import may have resolved it concurrently. Never overwrite a different identity.
        return updatedCount > 0 || await songDifficulties.AnyAsync(x => x.SSLeaderboardId == leaderboardId, token);
    }

    public static async Task<Maybe<SongDifficultyId>> GetSongDifficultyIdAsync(
        BLLeaderboardId leaderboardId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.SongDifficulties
                .Where(sd => sd.BLLeaderboardId == leaderboardId)
                .OrderBy(sd => sd.Id)
                .Select(sd => sd.Id)
                .Cast<SongDifficultyId?>()
                .FirstOrDefaultAsync(token) switch
            {
                null => None,
                var id => From(id.Value)
            };

    public static async Task<Maybe<SongDifficultyId>> GetSongDifficultyIdAsync(
        SSLeaderboardId leaderboardId, ServerDbContext dbContext, CancellationToken token)
        => await dbContext.SongDifficulties
                .Where(sd => sd.SSLeaderboardId == leaderboardId)
                .OrderBy(sd => sd.Id)
                .Select(sd => sd.Id)
                .Cast<SongDifficultyId?>()
                .FirstOrDefaultAsync(token) switch
            {
                null => None,
                var id => From(id.Value)
            };

    private readonly record struct BeatLeaderScoreWithStatistics(
        ScoreResponse Score,
        SongDifficultyId DifficultyId,
        Result<ScoreStatistics?> Statistics);
}