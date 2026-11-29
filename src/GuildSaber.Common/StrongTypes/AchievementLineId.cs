using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuildSaber.Common.StrongTypes;

[JsonConverter(typeof(AchievementLineIdJsonConverter))]
public readonly record struct AchievementLineId(int Value)
{
    public static bool TryParse(string? from, out AchievementLineId value)
    {
        if (int.TryParse(from, out var id))
        {
            value = new AchievementLineId(id);
            return true;
        }

        value = default;
        return false;
    }

    public override string ToString() => Value.ToString();
}

public sealed class AchievementLineIdJsonConverter : JsonConverter<AchievementLineId>
{
    public override AchievementLineId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var id)
            ? new AchievementLineId(id)
            : throw new JsonException("Cannot convert to AchievementLineId");

    public override void Write(Utf8JsonWriter writer, AchievementLineId value, JsonSerializerOptions options)
        => writer.WriteNumberValue(value.Value);
}