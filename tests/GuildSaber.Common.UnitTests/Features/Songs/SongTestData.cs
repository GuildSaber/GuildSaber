using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.BeatSaver.Models;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using BLResponses = GuildSaber.Common.Services.BeatLeader.Models.Responses;
using Version = GuildSaber.Common.Services.BeatSaver.Models.Version;

namespace GuildSaber.Common.UnitTests.Features.Songs;

internal static class SongTestData
{
    internal static BeatMap CreateBeatMap(SongHash hash, EDifficulty difficulty) => new()
    {
        Id = BeatSaverKey.TryCreate("abc12").Value, Name = "Test map", Description = "Test description",
        Uploader = new Uploader { Id = 1, Name = "Mapper", Avatar = "" },
        Metadata = new Metadata
        {
            Bpm = 120, Duration = 60, SongName = "Test song", SongSubName = "",
            LevelAuthorName = "Mapper", SongAuthorName = "Artist"
        },
        Stats = new Stats { Plays = 0, Downloads = 0, Upvotes = 0, Downvotes = 0, Score = 0 },
        Uploaded = "2026-10-11T12:00:00Z", Automapper = false, Ranked = false, Qualified = false,
        Versions =
        [
            new Version
            {
                Hash = hash, State = "Published", CreatedAt = new DateTimeOffset(2026, 10, 11, 12, 0, 0, TimeSpan.Zero),
                DownloadURL = "", CoverURL = "",
                PreviewURL = "",
                Diffs =
                [
                    new Diff
                    {
                        Characteristic = "Standard", Difficulty = difficulty.ToString(), Njs = NJS.TryCreate(10).Value,
                        Offset = 0,
                        Notes = 1,
                        Bombs = 0, Obstacles = 0, Nps = 1, Length = 1, Events = 0, Chroma = false, Me = false,
                        Ne = false, Cinema = false, Seconds = 1, MaxScore = MaxScore.TryCreate(115).Value,
                        ParitySummary = new ParitySummary { Errors = 0, Warns = 0, Resets = 0 }
                    }
                ]
            }
        ]
    };

    internal static BLResponses.LeaderboardsResponse CreateBeatLeaderResponse(SongHash hash, EDifficulty difficulty)
        => new()
        {
            Song = new BLResponses.Song
            {
                Id = "test", Hash = hash, Name = "Test", Author = "Artist", Mapper = "Mapper", MapperId = 1,
                CoverImage = "", DownloadUrl = "", Bpm = 120, Duration = 60, UploadTime = 0, Difficulties = []
            },
            Leaderboards =
            [
                new BLResponses.LeaderboardsInfoResponse
                {
                    Id = BLLeaderboardId.TryCreate("test-leaderboard").Value,
                    Difficulty = new BLResponses.DifficultyResponse
                    {
                        Id = 1, Value = (int)difficulty, Mode = 1, DifficultyName = difficulty.ToString(),
                        ModeName = "Standard",
                        Status = default, ModifierValues = null, ModifiersRating = null, NominatedTime = 0,
                        QualifiedTime = 0,
                        RankedTime = 0, SpeedTags = 0, StyleTags = 0, FeatureTags = 0, Stars = null,
                        PredictedAcc = null,
                        PassRating = null, AccRating = null, TechRating = null, Type = 0, Njs = 10, Nps = 1, Notes = 1,
                        Bombs = 0, Walls = 0, MaxScore = 115, Duration = 1, Requirements = default
                    }
                }
            ]
        };
}