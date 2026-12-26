using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuildSaber.Common.StrongTypes;

[JsonConverter(typeof(PointIdJsonConverter))]
public readonly record struct PointId(int Value)
{
    public static bool TryParse(string? from, out PointId value)
    {
        if (int.TryParse(from, out var id))
        {
            value = new PointId(id);
            return true;
        }

        value = default;
        return false;
    }

    public static implicit operator int(PointId id) => id.Value;

    public override string ToString() => Value.ToString();
}

public sealed class PointIdJsonConverter : JsonConverter<PointId>
{
    public override PointId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var id)
            ? new PointId(id)
            : throw new JsonException("Cannot convert to PointId");

    public override void Write(Utf8JsonWriter writer, PointId value, JsonSerializerOptions options)
        => writer.WriteNumberValue(value.Value);
}