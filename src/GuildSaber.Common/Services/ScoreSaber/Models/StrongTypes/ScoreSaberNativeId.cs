using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;

namespace GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;

/// <summary>
/// A 19-digit player ID issued by ScoreSaber itself.
/// </summary>
[JsonConverter(typeof(ScoreSaberNativeIdJsonConverter))]
public readonly record struct ScoreSaberNativeId
{
    public const ulong MinValue = 1_000_000_000_000_000_000;
    public const ulong MaxValue = 9_999_999_999_999_999_999;

    private readonly ulong _value;
    private ScoreSaberNativeId(ulong value) => _value = value;

    public static Result<ScoreSaberNativeId> TryParse(string? value)
        => value is { Length: 19 } && ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? TryCreate(id)
            : Failure<ScoreSaberNativeId>("A native ScoreSaber ID must contain 19 digits.");

    public static Result<ScoreSaberNativeId> TryCreate(ulong value)
        => value is < MinValue or > MaxValue
            ? Failure<ScoreSaberNativeId>("A native ScoreSaber ID must contain 19 digits.")
            : Success(new ScoreSaberNativeId(value));

    public static implicit operator ulong(ScoreSaberNativeId id) => id._value;
    public override string ToString() => _value.ToString();
}

public sealed class ScoreSaberNativeIdJsonConverter : JsonConverter<ScoreSaberNativeId>
{
    public override ScoreSaberNativeId Read(ref Utf8JsonReader reader, Type typeToConvert,
                                            JsonSerializerOptions options)
        => reader.TokenType switch
        {
            JsonTokenType.String when ScoreSaberNativeId.TryParse(reader.GetString()).TryGetValue(out var id) => id,
            JsonTokenType.Number when reader.TryGetUInt64(out var value)
                                      && ScoreSaberNativeId.TryCreate(value).TryGetValue(out var id) => id,
            _ => throw new JsonException("Invalid native ScoreSaber ID.")
        };

    public override void Write(Utf8JsonWriter writer, ScoreSaberNativeId value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString());
}