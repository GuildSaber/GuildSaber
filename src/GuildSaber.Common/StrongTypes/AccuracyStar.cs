using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;

namespace GuildSaber.Common.StrongTypes;

[JsonConverter(typeof(AccuracyStarJsonConverter))]
public readonly record struct AccuracyStar
{
    private AccuracyStar(float value) => Value = value;
    public float Value { get; }

    public static Result<AccuracyStar> TryCreate(float value)
        => float.IsFinite(value) && value >= 0
            ? Success(new AccuracyStar(value))
            : Failure<AccuracyStar>("Accuracy stars must be finite and non-negative.");

    public static AccuracyStar CreateUnsafe(float value) => new(value);

    public static implicit operator float(AccuracyStar star) => star.Value;

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

public sealed class AccuracyStarJsonConverter : JsonConverter<AccuracyStar>
{
    public override AccuracyStar Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetSingle(out var rawValue))
            throw new JsonException("Accuracy stars must be a JSON number.");

        return AccuracyStar.TryCreate(rawValue).TryGetValue(out var value, out var error)
            ? value
            : throw new JsonException(error);
    }

    public override void Write(Utf8JsonWriter writer, AccuracyStar value, JsonSerializerOptions options)
        => writer.WriteNumberValue(value);
}