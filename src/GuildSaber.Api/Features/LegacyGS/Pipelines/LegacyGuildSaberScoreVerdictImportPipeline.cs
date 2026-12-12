using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Api.Features.Guilds.ScoreVerdicts;
using GuildSaber.Common.Services.LegacyGuildSaber;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using Microsoft.EntityFrameworkCore;
using OldGSState = GuildSaber.Common.Services.LegacyGuildSaber.Models.EState;

namespace GuildSaber.Api.Features.LegacyGS.Pipelines;

public class LegacyGuildSaberScoreVerdictImportPipeline(
    ServerDbContext dbContext,
    LegacyGuildSaberApi legacyGuildSaberApi,
    ScoreVerdictService verdicts,
    ILogger<LegacyGuildSaberScoreVerdictImportPipeline> logger)
{
    private const int BatchSize = 128;

    public async Task ExecuteAsync(GuildId? guildId, PlayerId? playerId, CancellationToken token)
    {
        var members = dbContext.Members.Where(MemberService.ActiveMember);
        if (guildId.HasValue)
            members = members.Where(x => x.GuildId == guildId);
        if (playerId.HasValue)
            members = members.Where(x => x.PlayerId == playerId);

        // Legacy normalizes confirmed plays to Allowed, the same state as an automatic pass.
        var reviewedDifficulties =
            from map in dbContext.RankedMaps
            where map.Context.Type == Context.EContextType.Default && map.Requirements.NeedConfirmation
            from version in map.MapVersions
            select new { map.GuildId, version.SongDifficultyId };

        var candidates =
            from member in members
            join score in dbContext.Scores on member.PlayerId equals score.PlayerId
            join difficulty in dbContext.SongDifficulties on score.SongDifficultyId equals difficulty.Id
            let accounts = member.Player.LinkedAccounts
            where accounts.SteamId != null || accounts.MetaPCId != null || accounts.BLNativeId != null
                  || accounts.ScoreSaberId != null
            where difficulty.BLLeaderboardId != null || difficulty.SSLeaderboardId != null
            where reviewedDifficulties.Any(x => x.GuildId == member.GuildId && x.SongDifficultyId == difficulty.Id)
            where score.Verdicts.All(x => x.GuildId != member.GuildId)
            select new
            {
                member.GuildId,
                ScoreId = score.Id,
                score.BaseScore,
                score.SetAt,
                accounts.SteamId,
                accounts.MetaPCId,
                accounts.BLNativeId,
                accounts.ScoreSaberId,
                difficulty.BLLeaderboardId,
                difficulty.SSLeaderboardId,
                difficulty.Song.Hash,
                difficulty.Difficulty,
                GameMode = difficulty.GameMode.Name,
                HasEqualScore = dbContext.Scores.Any(other =>
                    other.PlayerId == score.PlayerId
                    && other.SongDifficultyId == score.SongDifficultyId
                    && other.BaseScore == score.BaseScore
                    && other.SetAt != score.SetAt)
            };

        var remaining = candidates;
        while (true)
        {
            var batch = await remaining
                .OrderBy(x => x.ScoreId)
                .ThenBy(x => x.GuildId)
                .Take(BatchSize)
                .ToArrayAsync(token);

            foreach (var score in batch)
            {
                var beatLeaderId = (BeatLeaderId?)score.SteamId ?? (BeatLeaderId?)score.MetaPCId ?? score.BLNativeId;
                var result = score.HasEqualScore
                    ? await legacyGuildSaberApi.GetRankedScoreStateByTimeAsync(
                        score.GuildId, beatLeaderId, score.ScoreSaberId, score.Hash, score.Difficulty,
                        score.GameMode, score.BaseScore, score.SetAt, token)
                    : await legacyGuildSaberApi.GetRankedScoreStateAsync(
                        score.GuildId, beatLeaderId, score.ScoreSaberId, score.BLLeaderboardId,
                        score.SSLeaderboardId, score.BaseScore, token);

                if (!result.TryGetValue(out var state))
                {
                    logger.LogWarning("Legacy verdict lookup failed for guild {GuildId}, score {ScoreId}: {Error}",
                        score.GuildId, score.ScoreId, result.Error);
                    continue;
                }

                if (state is not { } legacyState) continue;

                var decision = legacyState switch
                {
                    _ when legacyState.HasFlag(OldGSState.ScoringTeamDenied) => ScoreVerdictDecision.Refused,
                    _ when legacyState.HasFlag(OldGSState.ScoringTeamConfirmed) => ScoreVerdictDecision.Accepted,
                    _ when legacyState.HasFlag(OldGSState.NeedConfirmation) => null,
                    _ when legacyState.HasFlag(OldGSState.Denied) => ScoreVerdictDecision.Refused,
                    _ when legacyState.HasFlag(OldGSState.Allowed) => ScoreVerdictDecision.Accepted,
                    _ => (ScoreVerdictDecision?)null
                };
                if (decision.HasValue)
                    await verdicts.SetAsync(score.GuildId, score.ScoreId, decision.Value, createOnly: true, token);
            }

            if (batch.Length < BatchSize) return;

            var last = batch[^1];
            remaining = candidates.Where(x =>
                x.ScoreId > last.ScoreId || x.ScoreId == last.ScoreId && x.GuildId > last.GuildId);
        }
    }
}