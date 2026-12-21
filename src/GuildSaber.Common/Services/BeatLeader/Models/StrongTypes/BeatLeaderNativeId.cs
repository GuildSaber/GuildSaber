using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;

namespace GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;

/// <summary>
/// A Quest player ID issued by BeatLeader.
/// </summary>
[JsonConverter(typeof(BeatLeaderNativeIdJsonConverter))]
public readonly record struct BeatLeaderNativeId
{
    public const ulong MinValue = 1;
    public const ulong MaxValue = 99_999_999;

    private readonly ulong _value;
    private BeatLeaderNativeId(ulong value) => _value = value;

    public static Result<BeatLeaderNativeId> TryParse(string? value) => value switch
    {
        null => Failure<BeatLeaderNativeId>("BeatLeaderNativeId must not be null."),
        _ => ulong.TryParse(value, out var parsed)
            ? TryCreate(parsed)
            : Failure<BeatLeaderNativeId>("BeatLeaderNativeId must be a number.")
    };

    public static Result<BeatLeaderNativeId> TryCreate(ulong value)
        => value is < MinValue or > MaxValue
            ? Failure<BeatLeaderNativeId>($"BeatLeaderNativeId must be between {MinValue} and {MaxValue}.")
            : Success(new BeatLeaderNativeId(value));

    [return: NotNullIfNotNull(nameof(value))]
    public static BeatLeaderNativeId? CreateUnsafe(ulong? value)
        => value is null ? null : new BeatLeaderNativeId(value.Value);

    public static implicit operator ulong(BeatLeaderNativeId id) => id._value;
    public override string ToString() => _value.ToString();
}

public class BeatLeaderNativeIdJsonConverter : JsonConverter<BeatLeaderNativeId>
{
    public override BeatLeaderNativeId Read(ref Utf8JsonReader reader, Type typeToConvert,
                                            JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => !BeatLeaderNativeId.TryParse(reader.GetString())
                .TryGetValue(out var id, out var error)
                ? throw new JsonException($"Cannot convert to BeatLeaderNativeId: {error}")
                : id,
            JsonTokenType.Number when reader.TryGetUInt64(out var value) => !BeatLeaderNativeId.TryCreate(value)
                .TryGetValue(out var id, out var error)
                ? throw new JsonException($"Cannot convert to BeatLeaderNativeId: {error}")
                : id,
            _ => throw new JsonException("Cannot convert to BeatLeaderNativeId")
        };

    public override void Write(Utf8JsonWriter writer, BeatLeaderNativeId value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString());
}

public class NullableBeatLeaderNativeIdJsonConverter : JsonConverter<BeatLeaderNativeId?>
{
    public override BeatLeaderNativeId? Read(ref Utf8JsonReader reader, Type typeToConvert,
                                             JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.Null => null,
            JsonTokenType.String => string.IsNullOrWhiteSpace(reader.GetString())
                ? null
                : !BeatLeaderNativeId.TryParse(reader.GetString())
                    .TryGetValue(out var id, out var error)
                    ? throw new JsonException($"Cannot convert to BeatLeaderNativeId: {error}")
                    : id,
            JsonTokenType.Number when reader.TryGetUInt64(out var value) => !BeatLeaderNativeId.TryCreate(value)
                .TryGetValue(out var id, out var error)
                ? throw new JsonException($"Cannot convert to BeatLeaderNativeId: {error}")
                : id,
            _ => throw new JsonException("Cannot convert to BeatLeaderNativeId")
        };

    public override void Write(Utf8JsonWriter writer, BeatLeaderNativeId? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(value.ToString());
    }
}