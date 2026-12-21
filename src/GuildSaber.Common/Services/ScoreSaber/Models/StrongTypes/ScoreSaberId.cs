using System.Text.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;
using Platform = GuildSaber.Common.StrongTypes.PlatformAccountId.Platform;

namespace GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;

[JsonConverter(typeof(ScoreSaberIdJsonConverter))]
public readonly record struct ScoreSaberId
{
    public ScoreSaberId() => throw new InvalidOperationException("A ScoreSaber ID is required.");

    private ScoreSaberId(PlatformAccountId platformAccountId) => PlatformAccountId = platformAccountId;
    public PlatformAccountId PlatformAccountId { get; }

    public static Result<ScoreSaberId> TryParse(string? value)
        => PlatformAccountId.TryParse(value).Bind(FromPlatform);

    public static Result<ScoreSaberId> TryCreate(ulong value)
        => PlatformAccountId.TryCreate(value).Bind(FromPlatform);

    private static Result<ScoreSaberId> FromPlatform(PlatformAccountId id)
        => id.Kind is Platform.Steam or Platform.MetaPC or Platform.ScoreSaberNative
            ? Success(new ScoreSaberId(id))
            : Failure<ScoreSaberId>("A native BeatLeader ID cannot identify a ScoreSaber account.");

    public static implicit operator ulong(ScoreSaberId id) => id.PlatformAccountId;
    public static implicit operator ScoreSaberId(SteamId id) => new(id);
    public static implicit operator ScoreSaberId(MetaPCId id) => new(id);
    public static implicit operator ScoreSaberId(ScoreSaberNativeId id) => new(id);

    public override string ToString() => PlatformAccountId.ToString();
}

public class ScoreSaberIdJsonConverter : JsonConverter<ScoreSaberId>
{
    public override ScoreSaberId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType switch
        {
            JsonTokenType.String when ScoreSaberId.TryParse(reader.GetString()).TryGetValue(out var id) => id,
            JsonTokenType.Number when reader.TryGetUInt64(out var value)
                                      && ScoreSaberId.TryCreate(value).TryGetValue(out var id) => id,
            _ => throw new JsonException("Invalid ScoreSaber ID.")
        };

    public override void Write(Utf8JsonWriter writer, ScoreSaberId value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString());
}