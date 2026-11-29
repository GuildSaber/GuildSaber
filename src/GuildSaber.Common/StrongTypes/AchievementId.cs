using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuildSaber.Common.StrongTypes;

[JsonConverter(typeof(AchievementIdJsonConverter))]
public readonly record struct AchievementId(int Value) : IComparable<AchievementId>
{
    public int CompareTo(AchievementId other) => Value.CompareTo(other.Value);

    public static bool TryParse(string? from, out AchievementId value)
    {
        if (int.TryParse(from, out var id))
        {
            value = new AchievementId(id);
            return true;
        }

        value = default;
        return false;
    }

    public static implicit operator int(AchievementId id)
        => id.Value;

    public override string ToString()
        => Value.ToString();
}

public class AchievementIdJsonConverter : JsonConverter<AchievementId>
{
    public override AchievementId Read(ref Utf8JsonReader reader, Type typeToConvert,
                                       JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var id))
            return new AchievementId(id);

        if (reader.TokenType == JsonTokenType.String
            && options.NumberHandling.HasFlag(JsonNumberHandling.AllowReadingFromString)
            && int.TryParse(reader.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out id))
            return new AchievementId(id);

        throw new JsonException("Cannot convert to AchievementId");
    }

    public override void Write(Utf8JsonWriter writer, AchievementId value, JsonSerializerOptions options)
        => writer.WriteNumberValue(value.Value);
}