using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuildSaber.Common.StrongTypes;

[JsonConverter(typeof(GuildApplicationIdJsonConverter))]
public readonly record struct GuildApplicationId(Guid Value)
{
    public static bool TryParse(string? from, out GuildApplicationId value)
    {
        if (Guid.TryParse(from, out var id) && id != Guid.Empty)
        {
            value = new GuildApplicationId(id);
            return true;
        }

        value = default;
        return false;
    }

    public override string ToString() => Value.ToString();
}

public sealed class GuildApplicationIdJsonConverter : JsonConverter<GuildApplicationId>
{
    public override GuildApplicationId Read(ref Utf8JsonReader reader, Type typeToConvert,
                                            JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.String && GuildApplicationId.TryParse(reader.GetString(), out var id)
            ? id
            : throw new JsonException("Cannot convert to GuildApplicationId.");

    public override void Write(Utf8JsonWriter writer, GuildApplicationId value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.Value);
}