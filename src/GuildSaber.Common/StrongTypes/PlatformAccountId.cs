using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;

namespace GuildSaber.Common.StrongTypes;

/// <summary>
/// A Steam, Meta PC, BeatLeader Quest or native ScoreSaber account used for player lookup.
/// </summary>
[JsonConverter(typeof(PlatformAccountIdJsonConverter))]
[StructLayout(LayoutKind.Explicit)]
public readonly struct PlatformAccountId
{
    [FieldOffset(0)]
    public readonly Platform Kind;

    [FieldOffset(sizeof(Platform))]
    private readonly SteamId _steamId;

    [FieldOffset(sizeof(Platform))]
    private readonly MetaPCId _metaPCId;

    [FieldOffset(sizeof(Platform))]
    private readonly BeatLeaderNativeId _beatLeaderNativeId;

    [FieldOffset(sizeof(Platform))]
    private readonly ScoreSaberNativeId _scoreSaberNativeId;

    public PlatformAccountId() => throw new InvalidOperationException("A platform account ID is required.");

    private PlatformAccountId(SteamId id) => (_steamId, Kind) = (id, Platform.Steam);
    private PlatformAccountId(MetaPCId id) => (_metaPCId, Kind) = (id, Platform.MetaPC);
    private PlatformAccountId(BeatLeaderNativeId id) => (_beatLeaderNativeId, Kind) = (id, Platform.BeatLeaderNative);
    private PlatformAccountId(ScoreSaberNativeId id) => (_scoreSaberNativeId, Kind) = (id, Platform.ScoreSaberNative);

    public SteamId? SteamId => Kind == Platform.Steam ? _steamId : null;
    public MetaPCId? MetaPCId => Kind == Platform.MetaPC ? _metaPCId : null;
    public BeatLeaderNativeId? BeatLeaderNativeId => Kind == Platform.BeatLeaderNative ? _beatLeaderNativeId : null;
    public ScoreSaberNativeId? ScoreSaberNativeId => Kind == Platform.ScoreSaberNative ? _scoreSaberNativeId : null;

    public static Result<PlatformAccountId> TryParse(string? value)
        => value is { Length: > 0 } && value[0] != '0'
                                    && ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture,
                                        out var parsed)
            ? TryCreate(parsed)
            : Failure<PlatformAccountId>("A platform account ID must be a number.");

    public static bool TryParse(string? value, out PlatformAccountId id)
        => TryParse(value).TryGetValue(out id);

    public static Result<PlatformAccountId> TryCreate(ulong value) => value switch
    {
        > StrongTypes.SteamId.MaxValue
            => Services.ScoreSaber.Models.StrongTypes.ScoreSaberNativeId
                .TryCreate(value).Map(static id => (PlatformAccountId)id),
        >= StrongTypes.SteamId.MinValue
            => StrongTypes.SteamId.TryCreate(value).Map(static id => (PlatformAccountId)id),
        >= StrongTypes.MetaPCId.MinValue
            => StrongTypes.MetaPCId.TryCreate(value).Map(static id => (PlatformAccountId)id),
        _ => Services.BeatLeader.Models.StrongTypes.BeatLeaderNativeId
            .TryCreate(value).Map(static id => (PlatformAccountId)id)
    };

    public static implicit operator ulong(PlatformAccountId id) => id.Kind switch
    {
        Platform.Steam => id._steamId,
        Platform.MetaPC => id._metaPCId,
        Platform.BeatLeaderNative => id._beatLeaderNativeId,
        Platform.ScoreSaberNative => id._scoreSaberNativeId,
        _ => throw new InvalidOperationException("Invalid platform account ID kind.")
    };

    public static implicit operator PlatformAccountId(SteamId id) => new(id);
    public static implicit operator PlatformAccountId(MetaPCId id) => new(id);
    public static implicit operator PlatformAccountId(BeatLeaderNativeId id) => new(id);
    public static implicit operator PlatformAccountId(ScoreSaberNativeId id) => new(id);

    public override string ToString() => ((ulong)this).ToString();

    public enum Platform : byte
    {
        Steam,
        MetaPC,
        BeatLeaderNative,
        ScoreSaberNative
    }
}

public sealed class PlatformAccountIdJsonConverter : JsonConverter<PlatformAccountId>
{
    public override PlatformAccountId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType switch
        {
            JsonTokenType.String when PlatformAccountId.TryParse(reader.GetString(), out var id) => id,
            JsonTokenType.Number when reader.TryGetUInt64(out var value)
                                      && PlatformAccountId.TryCreate(value).TryGetValue(out var id) => id,
            _ => throw new JsonException("Invalid platform account ID.")
        };

    public override void Write(Utf8JsonWriter writer, PlatformAccountId value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString());
}