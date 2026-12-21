using System.Text.Json.Serialization;
using GuildSaber.Common.Services.BeatSaver.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;

namespace GuildSaber.Common.Services.ScoreSaber.Models.Responses;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "commandName", IgnoreUnrecognizedTypeDiscriminators = true)]
[JsonDerivedType(typeof(ScoreCommand), "score")]
internal record SocketCommand;

internal sealed record ScoreCommand([property: JsonRequired] ScoreSocketMessage CommandData) : SocketCommand;

public sealed record ScoreSocketMessage(
    [property: JsonRequired] SocketScore Score,
    [property: JsonRequired] SocketLeaderboard Leaderboard
);

public readonly record struct SocketScore(
    [property: JsonRequired] ScoreSaberScoreId Id,
    [property: JsonRequired] SocketPlayer LeaderboardPlayerInfo,
    [property: JsonRequired] int BaseScore,
    [property: JsonRequired] DateTimeOffset TimeSet
);

public readonly record struct SocketPlayer([property: JsonRequired] ScoreSaberId Id);

public readonly record struct SocketLeaderboard(
    [property: JsonRequired] SSLeaderboardId Id,
    [property: JsonRequired] string SongHash,
    [property: JsonRequired] SocketDifficulty Difficulty
);

public readonly record struct SocketDifficulty(
    [property: JsonRequired, JsonPropertyName("difficulty")] EDifficulty EDifficulty,
    [property: JsonRequired] SSGameMode GameMode
);