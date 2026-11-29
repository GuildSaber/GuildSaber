using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuildSaber.Common.StrongTypes;

[JsonConverter(typeof(AchievementPrerequisiteGroupIdJsonConverter))]
public readonly record struct AchievementPrerequisiteGroupId(int Value) : IComparable<AchievementPrerequisiteGroupId>
{
    public int CompareTo(AchievementPrerequisiteGroupId other) => Value.CompareTo(other.Value);
}

public sealed class AchievementPrerequisiteGroupIdJsonConverter : JsonConverter<AchievementPrerequisiteGroupId>
{
    public override AchievementPrerequisiteGroupId Read(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var id)
            ? new AchievementPrerequisiteGroupId(id)
            : throw new JsonException("Cannot convert to AchievementPrerequisiteGroupId");

    public override void Write(
        Utf8JsonWriter writer, AchievementPrerequisiteGroupId value, JsonSerializerOptions options)
        => writer.WriteNumberValue(value.Value);
}