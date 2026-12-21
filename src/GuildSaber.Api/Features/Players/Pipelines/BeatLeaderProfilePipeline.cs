using GuildSaber.Api.Features.Scores.Services;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Database.Contexts.Server;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GuildSaber.Api.Features.Players.Pipelines;

public sealed class BeatLeaderProfilePipeline(
    ServerDbContext dbContext,
    PlatformPlayerLookup players,
    BeatLeaderApi beatLeader,
    HmdResolverService hmdResolver,
    PlayerScoresPipeline scores,
    ILogger<BeatLeaderProfilePipeline> logger)
{
    public async Task ExecuteAsync(
        PlayerId playerId, BeatLeaderId verifiedId, bool changed, CancellationToken token)
    {
        if (!(await beatLeader.GetPlayerProfileWithStatsAsync(verifiedId, token)).TryGetValue(out var profile)
            || profile is null)
        {
            if (changed)
                await scores.ImportBeatLeaderScoresAsync(playerId, verifiedId, token);

            return;
        }

        if (!profile.TryGetProfileId(verifiedId, out var profileId))
        {
            logger.LogWarning("BeatLeader returned an unrelated profile for player {PlayerId}", playerId);
            return;
        }

        var player = dbContext.Players
            .Where(x => x.Id == playerId && x.LinkedAccounts.BeatLeaderId == verifiedId);
        var accounts = await player
            .Select(x => x.LinkedAccounts)
            .SingleOrDefaultAsync(token);

        if (accounts.BeatLeaderId is null) return;

        var platform = profileId.PlatformAccountId;
        var links = profile.LinkedIds;
        var resolved = accounts.ResolvePlatforms(platform.SteamId ?? links?.SteamId,
            platform.MetaPCId ?? links?.OculusPCId, platform.BeatLeaderNativeId ?? links?.QuestId);
        var hmd = profile.ScoreStats is { } stats ? await hmdResolver.ResolveHmdIdAsync(stats.TopHMD, token) : null;

        try
        {
            // A concurrent CC refresh takes precedence over this profile.
            var updated = await player
                .Where(x => x.LinkedAccounts == accounts)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.LinkedAccounts, resolved)
                    .SetProperty(x => x.Info.Country, profile.Country)
                    .SetProperty(x => x.HmdId, x => hmd ?? x.HmdId), token);

            if (updated == 0) return;

            players.Invalidate(accounts, resolved);
        }
        catch (PostgresException exception) when (exception.IsGameAccountConflict)
        {
            logger.LogWarning("A platform ID from the BeatLeader profile of player {PlayerId} is already in use",
                playerId);
        }

        if (changed || profileId != verifiedId && resolved != accounts)
            await scores.ImportBeatLeaderScoresAsync(playerId, profileId, token);
    }
}