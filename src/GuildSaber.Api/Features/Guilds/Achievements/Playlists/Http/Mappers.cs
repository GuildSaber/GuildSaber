using System.Linq.Expressions;
using GuildSaber.Api.Features.RankedScores;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;

namespace GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http;

public static class PlaylistMappers
{
    private static Expression<Func<MapVersion, PlaylistResponses.PlaylistSong>> MapPlaylistSongExpression
        => version => new PlaylistResponses.PlaylistSong(
            Hash: version.Song.Hash,
            Difficulties: new[]
            {
                new PlaylistResponses.PlaylistDifficultyData(
                    Characteristic: version.SongDifficulty.GameMode.Name,
                    Name: version.SongDifficulty.Difficulty.ToString())
            });

    // Join the matching pool by achievement ID so PostgreSQL can join versions once for the whole playlist.
    private static Expression<Func<PassAchievement, IQueryable<MapVersion>>> MapVersionsExpression(
        ServerDbContext dbContext) => self => dbContext.Achievements.OfType<PassAchievement>()
        .Where(achievement => achievement.Id == self.Id)
        .SelectMany(achievement => dbContext.RankedMaps.Where(map =>
            map.ContextId == achievement.ContextId && AchievementMapPool.Matches.Invoke(achievement, map)))
        .SelectMany(map => map.MapVersions);

    public static Expression<Func<PassAchievement, PlaylistResponses.Playlist>> MapPlaylistExpression(
        ServerDbContext dbContext, string? syncURL, string? image) => self => new PlaylistResponses.Playlist
    {
        PlaylistTitle = $"{self.Context.Guild.Info.SmallName} ({self.Context.Info.Name}) - {self.Info.Name}",
        PlaylistAuthor = $"{self.Context.Guild.Info.Name} (GuildSaber)",
        PlaylistDescription = $"A playlist for the achievement \"{self.Info.Name}\" in the guild" +
                              $" \"{self.Context.Guild.Info.Name}\" on the context \"{self.Context.Info.Name}\".",
        CustomData = new PlaylistResponses.PlaylistCustomData(SyncURL: syncURL),
        Songs = MapVersionsExpression(dbContext).Invoke(self)
            .Select(MapPlaylistSongExpression)
            .ToArray(),
        Image = image
    };

    public static Expression<Func<PassAchievement, PlaylistResponses.Playlist>> MapPlaylistPassedScoreExpression(
        ServerDbContext dbContext, PlayerId playerId, string? syncURL, string? image) => self
        => new PlaylistResponses.Playlist
        {
            PlaylistTitle =
                $"{self.Context.Guild.Info.SmallName} ({self.Context.Info.Name}) - {self.Info.Name} (Passed removed)",
            PlaylistAuthor = $"{self.Context.Guild.Info.Name} (GuildSaber)",
            PlaylistDescription =
                $"A playlist containing only the ranked maps for the achievement \"{self.Info.Name}\" in the" +
                $" guild \"{self.Context.Guild.Info.Name}\" on the context \"{self.Context.Info.Name}\" that you" +
                $" (playerId {playerId}) do not have a score on.",
            CustomData = new PlaylistResponses.PlaylistCustomData(SyncURL: syncURL),
            Songs = MapVersionsExpression(dbContext).Invoke(self)
                .Where(version => !dbContext.RankedScores.Where(RankedScoreExtensions.IsValidPassesExpression)
                    .Any(score =>
                        score.RankedMapId == version.RankedMapId
                        && score.PlayerId == playerId))
                .Select(MapPlaylistSongExpression)
                .ToArray(),
            Image = image
        };

    public static Expression<Func<PassAchievement, PlaylistResponses.Playlist>>
        MapPlaylistPassedOrPendingScoreExpression(
            ServerDbContext dbContext, PlayerId playerId, string? syncURL, string? image)
        => self => new PlaylistResponses.Playlist
        {
            PlaylistTitle =
                $"{self.Context.Guild.Info.SmallName} ({self.Context.Info.Name}) - {self.Info.Name} (Passed or Pending removed)",
            PlaylistAuthor = $"{self.Context.Guild.Info.Name} (GuildSaber)",
            PlaylistDescription =
                $"A playlist containing only the ranked maps for the achievement \"{self.Info.Name}\" in the" +
                $" guild \"{self.Context.Guild.Info.Name}\" on the context \"{self.Context.Info.Name}\" that you" +
                $" (playerId {playerId}) do not have a score on.",
            CustomData = new PlaylistResponses.PlaylistCustomData(SyncURL: syncURL),
            Songs = MapVersionsExpression(dbContext).Invoke(self)
                .Where(version => !dbContext.RankedScores.Where(RankedScoreExtensions.IsValidOrPendingExpression)
                    .Any(score =>
                        score.RankedMapId == version.RankedMapId
                        && score.PlayerId == playerId))
                .Select(MapPlaylistSongExpression)
                .ToArray(),
            Image = image
        };
}