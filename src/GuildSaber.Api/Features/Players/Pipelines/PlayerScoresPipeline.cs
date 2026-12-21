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
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Api.Features.Players.Pipelines;

public sealed class PlayerScoresPipeline(
    ServerDbContext dbContext,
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
    private const int MaxConcurrentStatisticsRequests = 10;

    private readonly record struct BeatLeaderScoreWithStatistics(
        ScoreResponse Score,
        SongDifficultyId DifficultyId,
        Result<ScoreStatistics?> Statistics);

    public async Task RecalculatePlayerScoresAsync(PlayerId playerId, CancellationToken token)
    {
        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Recalculating scores for player {PlayerId}", playerId);

        // Caches might not reflect latest changes, so we clear them first.
        await addOrUpdatePipeline.ClearPlayerCacheAsync(playerId, token);

        var count = 0;
        var contextsWithPoints = new Dictionary<ContextId, Context>();
        var cursor = 0;

        while (true)
        {
            var after = new ScoreId(cursor);
            var scores = await dbContext.Scores
                .Where(s => s.PlayerId == playerId && s.Id > after)
                .OrderBy(s => s.Id)
                .Take(ScoreBatchSize)
                .ToArrayAsync(token);

            if (scores.Length == 0)
                break;

            foreach (var score in scores)
            {
                var pipelineResult = await addOrUpdatePipeline.RecalculateAsync(score, guildId: null, token);
                count++;
                foreach (var context in pipelineResult.ImpactedContextsWithPoints)
                    contextsWithPoints.TryAdd(context.Id, context);
            }

            cursor = scores[^1].Id.Value;
        }

        foreach (var context in contextsWithPoints.Values)
            await memberPointStatsPipeline.ExecuteAsync(playerId, context, token);

        var memberships = await dbContext.ContextMembers
            .Where(x => x.PlayerId == playerId)
            .Select(x => new { x.GuildId, x.ContextId })
            .ToArrayAsync(token);

        foreach (var membership in memberships)
            await memberAchievementStatsPipeline.ExecuteAsync(playerId, membership.GuildId, membership.ContextId,
                token);

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Completed recalculating {count} scores for player {PlayerId}", count, playerId);
    }

    public async Task ImportBeatLeaderScoresAsync(PlayerId playerId, BeatLeaderId beatLeaderId, CancellationToken token)
    {
        if (await dbContext.FindByPlatformAsync(beatLeaderId.PlatformAccountId, token) != playerId) return;

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Importing BeatLeader scores for player {PlayerId}", playerId);

        var count = 0;
        var contextsWithPoints = new Dictionary<ContextId, Context>();

        try
        {
            await foreach (var match in FetchBeatLeaderScoreStatisticsAsync(playerId, beatLeaderId, token))
            {
                var score = await match.Score.MapAsync(playerId, match.DifficultyId, match.Statistics,
                    hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token);
                var platformId = match.Score.PlayerId.PlatformAccountId;

                if (await addOrUpdatePipeline.ImportAsync(score, platformId, token) is not { } pipelineResult)
                {
                    if (match.Score.PlayerId == beatLeaderId) break;
                    continue;
                }

                count++;
                foreach (var context in pipelineResult.ImpactedContextsWithPoints)
                    contextsWithPoints.TryAdd(context.Id, context);
            }
        }
        catch (ErrorException)
        {
            // Earlier scores are already ranked even if a later download failed.
            await RefreshMemberStatsAsync(playerId, contextsWithPoints.Values, token);
            throw;
        }

        await RefreshMemberStatsAsync(playerId, contextsWithPoints.Values, token);
        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Completed importing {count} BeatLeader scores for player {PlayerId}", count,
                playerId);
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
                        && await dbContext.FindByPlatformAsync(platformId, token) != playerId)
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
            => new(score, difficultyId,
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
        if (await dbContext.FindByPlatformAsync(scoreSaberId.PlatformAccountId, token) != playerId) return;

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Importing ScoreSaber scores for player {PlayerId}", playerId);

        var initialRequest = new ScoreSaberApi.PaginatedRequestOptions<PlayerScoresSortBy>
        {
            Page = 1,
            PageSize = 100,
            MaxPage = int.MaxValue,
            SortBy = PlayerScoresSortBy.Recent
        };

        var count = 0;
        var contextsWithPoints = new Dictionary<ContextId, Context>();

        // Earlier pages still count toward member stats if a later page fails.
        string? pageError = null;

        await foreach (var playerScore in scoreSaberApi.GetPlayerScores(scoreSaberId, initialRequest, token)
                           .SelectMany(page => page.TapError(error => pageError = error).GetValueOrDefault() ?? [])
                           .Where(x => x.Score.PlayOutcome == PlayOutcome.Clear)
                           .WithCancellation(token))
        {
            var platformId = playerScore.Score.Player.Id.PlatformAccountId;

            if (playerScore.Score.Player.Id != scoreSaberId
                && await dbContext.FindByPlatformAsync(platformId, token) != playerId)
                continue;

            if (!(await ResolveSongDifficultyIdAsync(playerScore.Leaderboard, dbContext, token))
                .TryGetValue(out var difficultyId)) continue;

            var abstractScore = await playerScore.Score.MapAsync(playerId, difficultyId,
                await scoreSaberApi.FetchStatisticsForImportAsync(playerScore.Score.Id, logger, token),
                hmdResolver.ResolveHmdIdAsync, controllerResolver.ResolveControllerIdAsync, token);

            if (await addOrUpdatePipeline.ImportAsync(abstractScore, platformId, token) is not { } pipelineResult)
            {
                if (playerScore.Score.Player.Id == scoreSaberId) break;
                continue;
            }

            count++;
            foreach (var context in pipelineResult.ImpactedContextsWithPoints)
                contextsWithPoints.TryAdd(context.Id, context);
        }

        await RefreshMemberStatsAsync(playerId, contextsWithPoints.Values, token);
        if (pageError is not null) throw new ErrorException(pageError);

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Completed importing {count} ScoreSaber scores for player {PlayerId}", count,
                playerId);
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
            .Where(candidate
                => SSGameMode.TryCreate(candidate.GameMode).TryGetValue(out var mode)
                   && string.Equals(mode, gameMode, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();

        if (matches is not [var match])
            return None;

        var songDifficulties = dbContext.SongDifficulties.Where(x => x.Id == match.Id);
        var updatedCount = await songDifficulties
            .Where(x => x.SSLeaderboardId == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.SSLeaderboardId, leaderboardId), token);

        // Another import may have resolved it concurrently. Never overwrite a different identity.
        return updatedCount > 0 || await songDifficulties.AnyAsync(x => x.SSLeaderboardId == leaderboardId, token)
            ? From(match.Id)
            : None;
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
                .Select(sd => sd.Id)
                .Cast<SongDifficultyId?>()
                .FirstOrDefaultAsync(token) switch
            {
                null => None,
                var id => From(id.Value)
            };
}