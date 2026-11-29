using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;

namespace GuildSaber.Common.StrongTypes;

[JsonConverter(typeof(DifficultyStarJsonConverter))]
public readonly record struct DifficultyStar
{
    private DifficultyStar(float value) => Value = value;
    public float Value { get; }

    public static Result<DifficultyStar> TryCreate(float value)
        => float.IsFinite(value) && value >= 0
            ? Success(new DifficultyStar(value))
            : Failure<DifficultyStar>("Difficulty stars must be finite and non-negative.");

    public static DifficultyStar CreateUnsafe(float value) => new(value);

    public static implicit operator float(DifficultyStar star) => star.Value;

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

public sealed class DifficultyStarJsonConverter : JsonConverter<DifficultyStar>
{
    public override DifficultyStar Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetSingle(out var rawValue))
            throw new JsonException("Difficulty stars must be a JSON number.");

        return DifficultyStar.TryCreate(rawValue).TryGetValue(out var value, out var error)
            ? value
            : throw new JsonException(error);
    }

    public override void Write(Utf8JsonWriter writer, DifficultyStar value, JsonSerializerOptions options)
        => writer.WriteNumberValue(value);
}