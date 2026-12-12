using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuildSaber.Common.StrongTypes;

[JsonConverter(typeof(NotificationIdJsonConverter))]
public readonly record struct NotificationId(long Value)
{
    public static bool TryParse(string? from, out NotificationId value)
    {
        if (long.TryParse(from, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
        {
            value = new NotificationId(id);
            return true;
        }

        value = default;
        return false;
    }

    public static bool operator <(NotificationId left, NotificationId right) => left.Value < right.Value;
    public static bool operator >(NotificationId left, NotificationId right) => left.Value > right.Value;
    public static bool operator <=(NotificationId left, NotificationId right) => left.Value <= right.Value;
    public static bool operator >=(NotificationId left, NotificationId right) => left.Value >= right.Value;

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

public sealed class NotificationIdJsonConverter : JsonConverter<NotificationId>
{
    public override NotificationId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.String && NotificationId.TryParse(reader.GetString(), out var id)
            ? id
            : throw new JsonException("A notification ID must be a positive integer string.");

    public override void Write(Utf8JsonWriter writer, NotificationId value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString());
}