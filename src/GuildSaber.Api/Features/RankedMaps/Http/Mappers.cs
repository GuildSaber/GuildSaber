using System.Linq.Expressions;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.RankedScores;
using GuildSaber.Api.Features.RankedScores.Http;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.Server.Songs;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties.GameModes;
using GuildSaber.Database.Models.StrongTypes;

namespace GuildSaber.Api.Features.RankedMaps.Http;

public static class RankedMapMappers
{
    private static Func<RankedMap, RankedMapResponses.RankedMap>? _mapRankedMapImpl;
    private static Func<Song, RankedMapResponses.Song>? _mapSongImpl;
    private static Func<SongDifficulty, RankedMapResponses.SongDifficulty>? _mapSongDifficultyImpl;
    private static Func<MapVersion, RankedMapResponses.MapVersion>? _mapVersionImpl;

    internal static Expression<Func<RankedMap, IEnumerable<MapVersion>>> VersionsInDisplayOrder
        => map => map.MapVersions.OrderBy(x => x.Order)
            .ThenBy(x => (long)x.SongDifficultyId).ThenBy(x => (int)x.PlayModeId);

    internal sealed record MapAchievements(RankedMapId Id, bool Passed, PassAchievementDetails[] Matches);

    internal sealed record PassAchievementDetails(
        AchievementResponses.AchievementSummary? Summary,
        Xp? PerPassXp,
        CategoryId[] RewardedCategories);

    [Expandable(nameof(MapRankedMapExpression))]
    public static RankedMapResponses.RankedMap Map(this RankedMap self)
        => (_mapRankedMapImpl ??= MapRankedMapExpression().Compile())(self);

    public static Expression<Func<RankedMap, RankedMapResponses.RankedMapSimple>> MapRankedMapSimpleExpression()
        => self => new RankedMapResponses.RankedMapSimple(
            self.Id,
            self.ThreadId,
            self.GuildId,
            self.ContextId,
            self.Info.Map(),
            self.Requirements.Map(),
            self.Rating.Map(),
            VersionsInDisplayOrder.Invoke(self).Select(x => x.Map()).ToArray(),
            self.Categories.Select(x => (int)x.Id).ToArray());

    /// <warning>.AsExpandable() must be called with this expression</warning>
    public static Expression<Func<RankedMap, RankedMapResponses.RankedMap>> MapRankedMapExpression()
        => MapVisibleRankedMapExpression(achievement => !achievement.HideUntilEarned);

    private static Expression<Func<RankedMap, IEnumerable<PassAchievement>>> MatchingAchievements(
        Expression<Func<Achievement, bool>> visible)
        => map => map.Context.Achievements.OfType<PassAchievement>()
            .Where(achievement => visible.Invoke(achievement) && AchievementMapPool.Matches.Invoke(achievement, map));

    public static Expression<Func<RankedMap, RankedMapResponses.RankedMap>> MapVisibleRankedMapExpression(
        Expression<Func<Achievement, bool>> visible)
        => self => WithAchievements(MapRankedMapSimpleExpression().Invoke(self),
            MatchingAchievements(visible).Invoke(self)
                .Where(achievement => !achievement.ExcludeFromRankedMaps)
                .OrderBy(achievement => achievement.Id)
                .Select(achievement => AchievementMappers.MapPassSummaryExpression.Invoke(achievement))
                .ToArray());

    private static RankedMapResponses.RankedMap WithAchievements(
        RankedMapResponses.RankedMapSimple map, AchievementResponses.AchievementSummary[] achievements)
        => new(map.Id, map.ThreadId, map.GuildId, map.ContextId, map.Info, map.Requirements, map.Rating, map.Versions,
            map.CategoryIds, achievements);

    internal static Expression<Func<RankedMap, MapAchievements>> MapAchievementsExpression(
        PlayerId playerId, Expression<Func<Achievement, bool>> visible)
        => map => new MapAchievements(
            map.Id,
            map.RankedScores.Any(score => score.PlayerId == playerId
                                          && RankedScoreExtensions.IsValidPassesExpression.Invoke(score)),
            MatchingAchievements(visible).Invoke(map)
                .Where(achievement => !achievement.ExcludeFromRankedMaps || achievement.PerPassXp != null)
                .OrderBy(achievement => achievement.Id)
                .Select(achievement => new PassAchievementDetails(
                    achievement.ExcludeFromRankedMaps
                        ? null
                        : AchievementMappers.MapPassSummaryExpression.Invoke(achievement),
                    achievement.PerPassXp,
                    map.Categories
                        .Where(category => achievement.PerPassXp != null
                                           && AchievementMapPool.RewardsCategory.Invoke(achievement, category))
                        .Select(category => category.Id)
                        .ToArray()))
                .ToArray());

    /// <warning>.AsExpandable() must be called with this expression</warning>
    public static Expression<Func<RankedMap, RankedMapResponses.RankedMapWithScores>> MapRankedMapWithScoresExpression(
        PlayerId playerId, Expression<Func<Achievement, bool>> visible) => self
        => WithScores(
            MapRankedMapSimpleExpression().Invoke(self),
            self.RankedScores.AsQueryable()
                .Where(x => x.PlayerId == playerId && x.IsSelected)
                .Select(x => x.Map())
                .ToArray(),
            MapAchievementsExpression(playerId, visible).Invoke(self));

    private static Xp ToXp(double amount) => Xp.CreateUnsafe((float)Math.Min(amount, Xp.MaxValue)).Value;

    internal static RankedMapResponses.RankedMapWithScores WithScores(
        RankedMapResponses.RankedMapSimple map, RankedScoreResponses.RankedScore[] scores, MapAchievements achievements)
    {
        var summaries = achievements.Matches.Select(x => x.Summary)
            .OfType<AchievementResponses.AchievementSummary>().ToArray();
        var rankedMap = WithAchievements(map, summaries);
        var xp = achievements.Passed
            ? 0
            : achievements.Matches.Sum(x => (double)(float)x.PerPassXp.GetValueOrDefault());

        if (xp == 0)
            return new RankedMapResponses.RankedMapWithScores(rankedMap, scores);

        return new RankedMapResponses.RankedMapWithScores(rankedMap, scores)
        {
            EstimatedPassXp = ToXp(xp),
            EstimatedPassXpByCategory = achievements.Matches
                .SelectMany(x => x.RewardedCategories, (reward, category) => (category, reward.PerPassXp))
                .GroupBy(x => x.category)
                .OrderBy(group => group.Key)
                .Select(group => new RankedMapResponses.CategoryPassXp(group.Key,
                    ToXp(group.Sum(x => (double)(float)x.PerPassXp.GetValueOrDefault()))))
                .Where(x => x.Amount > default(Xp))
                .ToArray()
        };
    }

    public static RankedMapResponses.RankedMapInfo Map(this RankedMapInfo self) => new(
        CreatedAt: self.CreatedAt,
        EditedAt: self.EditedAt
    );

    public static RankedMapResponses.RankedMapRating Map(this RankedMapRating self) => new(
        AccStar: self.AccStar,
        DiffStar: self.DiffStar
    );

    public static RankedMapRequests.RankedMapRequirements Map(this RankedMapRequirements self) => new(
        NeedConfirmation: self.NeedConfirmation,
        NeedFullCombo: self.NeedFullCombo,
        MaxPauseDurationSec: self.MaxPauseDurationSec,
        ProhibitedModifiers: self.ProhibitedModifiers.Map(),
        MandatoryModifiers: self.MandatoryModifiers.Map(),
        MinAccuracy: self.MinAccuracy
    );

    [Expandable(nameof(MapSongExpression))]
    public static RankedMapResponses.Song Map(this Song self)
        => (_mapSongImpl ??= MapSongExpression().Compile())(self);

    public static Expression<Func<Song, RankedMapResponses.Song>> MapSongExpression() => self
        => new RankedMapResponses.Song(
            Id: self.Id,
            Hash: self.Hash,
            Key: self.BeatSaverKey,
            UploadedAt: self.UploadedAt,
            Info: new RankedMapResponses.SongInfo(
                BeatSaverName: self.Info.BeatSaverName,
                Name: self.Info.SongName,
                SubName: self.Info.SongSubName,
                AuthorName: self.Info.SongAuthorName,
                MapperName: self.Info.MapperName
            ),
            Stats: new RankedMapResponses.SongStats(
                BPM: self.Stats.BPM,
                DurationSec: self.Stats.DurationSec,
                IsAutoMapped: self.Stats.IsAutoMapped
            )
        );

    [Expandable(nameof(MapSongDifficultyExpression))]
    public static RankedMapResponses.SongDifficulty Map(this SongDifficulty self)
        => (_mapSongDifficultyImpl ??= MapSongDifficultyExpression().Compile())(self);

    public static Expression<Func<SongDifficulty, RankedMapResponses.SongDifficulty>> MapSongDifficultyExpression()
        => self => new RankedMapResponses.SongDifficulty(
            self.Id,
            self.BLLeaderboardId,
            self.SSLeaderboardId,
            self.Difficulty,
            self.GameMode.Name,
            new RankedMapResponses.SongDifficultyStats(
                self.Stats.MaxScore,
                self.Stats.NoteJumpSpeed,
                self.Stats.NoteCount,
                self.Stats.BombCount,
                self.Stats.ObstacleCount,
                self.Stats.NotesPerSecond,
                self.Stats.Duration));

    public static RankedMapResponses.SongDifficulty Map(this SongDifficulty self, GameMode gameMode) => new(
        Id: self.Id,
        BLLeaderboardId: self.BLLeaderboardId,
        SSLeaderboardId: self.SSLeaderboardId,
        Difficulty: self.Difficulty,
        GameMode: gameMode.Name,
        Stats: new RankedMapResponses.SongDifficultyStats(
            MaxScore: self.Stats.MaxScore,
            NJS: self.Stats.NoteJumpSpeed,
            NoteCount: self.Stats.NoteCount,
            BombCount: self.Stats.BombCount,
            ObstacleCount: self.Stats.ObstacleCount,
            NotesPerSecond: self.Stats.NotesPerSecond,
            Duration: self.Stats.Duration
        ));

    public static RankedMapResponses.MapVersion Map(
        this MapVersion self, Song song, SongDifficulty songDifficulty, GameMode gameMode) => new(
        AddedAt: self.AddedAt,
        Order: self.Order,
        Song: song.Map(),
        Difficulty: songDifficulty.Map(gameMode)
    );

    [Expandable(nameof(MapVersionExpression))]
    public static RankedMapResponses.MapVersion Map(this MapVersion self)
        => (_mapVersionImpl ??= MapVersionExpression().Compile())(self);

    public static Expression<Func<MapVersion, RankedMapResponses.MapVersion>> MapVersionExpression()
        => self => new RankedMapResponses.MapVersion(
            self.AddedAt,
            self.Order,
            self.Song.Map(),
            self.SongDifficulty.Map());

    public static Result<RankedMapRequirements, List<KeyValuePair<string, string[]>>> Map(
        this RankedMapRequests.RankedMapRequirements self)
    {
        List<KeyValuePair<string, string[]>> validationErrors = [];
        var accuracyResult = self.MinAccuracy.HasValue
            ? Accuracy.TryCreate(self.MinAccuracy.Value)
            : null as Result<Accuracy>?;

        var accuracy = default(Accuracy);
        if (accuracyResult is not null && !accuracyResult.Value.TryGetValue(out accuracy, out var accError))
            validationErrors.Add(new KeyValuePair<string, string[]>("MinAccuracy", [accError]));

        var prohibitedModifiersResult = self.ProhibitedModifiers.Map();
        if (!prohibitedModifiersResult.TryGetValue(out var prohibitedModifiers, out var probModError))
            validationErrors.Add(new KeyValuePair<string, string[]>("ProhibitedModifiers", [probModError]));

        var mandatoryModifiersResult = self.MandatoryModifiers.Map();
        if (!mandatoryModifiersResult.TryGetValue(out var mandatoryModifiers, out var mandModError))
            validationErrors.Add(new KeyValuePair<string, string[]>("MandatoryModifiers", [mandModError]));

        if (validationErrors.Count > 0)
            return Failure<RankedMapRequirements, List<KeyValuePair<string, string[]>>>(validationErrors);

        return new RankedMapRequirements(
            MinAccuracy: accuracyResult is null ? null : accuracy,
            ProhibitedModifiers: prohibitedModifiers,
            MandatoryModifiers: mandatoryModifiers,
            NeedConfirmation: self.NeedConfirmation,
            NeedFullCombo: self.NeedFullCombo,
            MaxPauseDurationSec: self.MaxPauseDurationSec
        );
    }

    public static RankedMapRequests.EModifiers Map(this AbstractScore.EModifiers self) =>
        Enum.GetValues<AbstractScore.EModifiers>()
            .Where(flag => flag != AbstractScore.EModifiers.None && self.HasFlag(flag))
            .Select(flag => flag switch
            {
                AbstractScore.EModifiers.NoObstacles => RankedMapRequests.EModifiers.NoObstacles,
                AbstractScore.EModifiers.NoBombs => RankedMapRequests.EModifiers.NoBombs,
                AbstractScore.EModifiers.NoFail => RankedMapRequests.EModifiers.NoFail,
                AbstractScore.EModifiers.SlowerSong => RankedMapRequests.EModifiers.SlowerSong,
                AbstractScore.EModifiers.BatteryEnergy => RankedMapRequests.EModifiers.BatteryEnergy,
                AbstractScore.EModifiers.InstaFail => RankedMapRequests.EModifiers.InstaFail,
                AbstractScore.EModifiers.SmallNotes => RankedMapRequests.EModifiers.SmallNotes,
                AbstractScore.EModifiers.ProMode => RankedMapRequests.EModifiers.ProMode,
                AbstractScore.EModifiers.FasterSong => RankedMapRequests.EModifiers.FasterSong,
                AbstractScore.EModifiers.StrictAngles => RankedMapRequests.EModifiers.StrictAngles,
                AbstractScore.EModifiers.DisappearingArrows => RankedMapRequests.EModifiers.DisappearingArrows,
                AbstractScore.EModifiers.GhostNotes => RankedMapRequests.EModifiers.GhostNotes,
                AbstractScore.EModifiers.NoArrows => RankedMapRequests.EModifiers.NoArrows,
                AbstractScore.EModifiers.SuperFastSong => RankedMapRequests.EModifiers.SuperFastSong,
                AbstractScore.EModifiers.OldDots => RankedMapRequests.EModifiers.OldDots,
                AbstractScore.EModifiers.OffPlatform => RankedMapRequests.EModifiers.OffPlatform,
                AbstractScore.EModifiers.ProhibitedDefaults => RankedMapRequests.EModifiers.ProhibitedDefaults,
                AbstractScore.EModifiers.None => RankedMapRequests.EModifiers.None,
                AbstractScore.EModifiers.Unk => RankedMapRequests.EModifiers.Unk,
                _ => throw new ArgumentOutOfRangeException(nameof(flag))
            })
            .Aggregate(RankedMapRequests.EModifiers.None, (acc, mapped) => acc | mapped);

    public static Result<AbstractScore.EModifiers> Map(this RankedMapRequests.EModifiers self) =>
        Enum.GetValues<RankedMapRequests.EModifiers>()
            .Where(flag => flag != RankedMapRequests.EModifiers.None && self.HasFlag(flag))
            .Select(flag => flag switch
            {
                RankedMapRequests.EModifiers.NoObstacles => AbstractScore.EModifiers.NoObstacles,
                RankedMapRequests.EModifiers.NoBombs => AbstractScore.EModifiers.NoBombs,
                RankedMapRequests.EModifiers.NoFail => AbstractScore.EModifiers.NoFail,
                RankedMapRequests.EModifiers.SlowerSong => AbstractScore.EModifiers.SlowerSong,
                RankedMapRequests.EModifiers.BatteryEnergy => AbstractScore.EModifiers.BatteryEnergy,
                RankedMapRequests.EModifiers.InstaFail => AbstractScore.EModifiers.InstaFail,
                RankedMapRequests.EModifiers.SmallNotes => AbstractScore.EModifiers.SmallNotes,
                RankedMapRequests.EModifiers.ProMode => AbstractScore.EModifiers.ProMode,
                RankedMapRequests.EModifiers.FasterSong => AbstractScore.EModifiers.FasterSong,
                RankedMapRequests.EModifiers.StrictAngles => AbstractScore.EModifiers.StrictAngles,
                RankedMapRequests.EModifiers.DisappearingArrows => AbstractScore.EModifiers.DisappearingArrows,
                RankedMapRequests.EModifiers.GhostNotes => AbstractScore.EModifiers.GhostNotes,
                RankedMapRequests.EModifiers.NoArrows => AbstractScore.EModifiers.NoArrows,
                RankedMapRequests.EModifiers.SuperFastSong => AbstractScore.EModifiers.SuperFastSong,
                RankedMapRequests.EModifiers.OldDots => AbstractScore.EModifiers.OldDots,
                RankedMapRequests.EModifiers.OffPlatform => AbstractScore.EModifiers.OffPlatform,
                RankedMapRequests.EModifiers.ProhibitedDefaults => AbstractScore.EModifiers.ProhibitedDefaults,
                RankedMapRequests.EModifiers.None => AbstractScore.EModifiers.None,
                RankedMapRequests.EModifiers.Unk => AbstractScore.EModifiers.Unk,
                _ => throw new ArgumentOutOfRangeException(nameof(flag))
            })
            .Aggregate(AbstractScore.EModifiers.None, (acc, mapped) => acc | mapped);
}