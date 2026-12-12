using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.RankedScores.Http;

namespace GuildSaber.Api.Features.RankedMaps.Http;

public static class RankedMapResponses
{
    public record RankedMapInfo(DateTimeOffset CreatedAt, DateTimeOffset EditedAt);

    public record RankedMapRating(float AccStar, float DiffStar);

    public record SongStats(
        float BPM,
        float DurationSec,
        bool IsAutoMapped
    );

    public record SongInfo(
        string BeatSaverName,
        string Name,
        string SubName,
        string AuthorName,
        string MapperName
    );

    public record Song(
        int Id,
        SongHash Hash,
        BeatSaverKey? Key,
        DateTimeOffset UploadedAt,
        SongInfo Info,
        SongStats Stats
    );

    public record SongDifficulty(
        long Id,
        BLLeaderboardId? BLLeaderboardId,
        SSLeaderboardId? SSLeaderboardId,
        EDifficulty Difficulty,
        string GameMode,
        SongDifficultyStats Stats
    );

    public record SongDifficultyStats(
        int MaxScore,
        float NJS,
        int NoteCount,
        int BombCount,
        int ObstacleCount,
        float NotesPerSecond,
        double Duration
    );

    public record MapVersion(
        DateTimeOffset AddedAt,
        byte Order,
        Song Song,
        SongDifficulty Difficulty
    );

    public record RankedMapSimple(
        RankedMapId Id,
        MapRequestThreadId ThreadId,
        GuildId GuildId,
        int ContextId,
        RankedMapInfo Info,
        RankedMapRequests.RankedMapRequirements Requirements,
        RankedMapRating Rating,
        MapVersion[] Versions,
        int[] CategoryIds
    );

    public record RankedMap(
        RankedMapId Id,
        MapRequestThreadId ThreadId,
        GuildId GuildId,
        int ContextId,
        RankedMapInfo Info,
        RankedMapRequests.RankedMapRequirements Requirements,
        RankedMapRating Rating,
        MapVersion[] Versions,
        int[] CategoryIds,
        AchievementResponses.AchievementSummary[] Achievements
    );

    /// <summary>XP credited to a category by a first qualifying pass.</summary>
    public readonly record struct CategoryPassXp(CategoryId CategoryId, Xp Amount);

    public record RankedMapWithScores(
        RankedMap RankedMap,
        RankedScoreResponses.RankedScore[] RankedScores
    )
    {
        /// <summary>
        /// Context XP the player's first qualifying pass would earn from achievements visible to the viewer,
        /// including those excluded from ranked map summaries.
        /// Absent when the map already counts as passed or has no visible per-pass XP.
        /// </summary>
        public Xp? EstimatedPassXp { get; init; }

        /// <summary>
        /// Positive category gains from the same rewards as <see cref="EstimatedPassXp" />.
        /// A reward can credit several categories while counting only once toward context XP.
        /// Empty when no category gains XP. Absent when there is no pass estimate or on older servers.
        /// </summary>
        public CategoryPassXp[]? EstimatedPassXpByCategory { get; init; }
    }
}