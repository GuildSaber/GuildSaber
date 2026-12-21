using System.Text.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;
using Platform = GuildSaber.Common.StrongTypes.PlatformAccountId.Platform;

namespace GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;

[JsonConverter(typeof(BeatLeaderIdJsonConverter))]
public readonly struct BeatLeaderId
{
    public BeatLeaderId() => throw new InvalidOperationException(
        "BeatLeaderId cannot be default. Use the constructor with a valid ID.");

    private BeatLeaderId(PlatformAccountId platformAccountId) => PlatformAccountId = platformAccountId;
    public PlatformAccountId PlatformAccountId { get; }

    private static Func<string, string> VerificationUrl =>
        id => $"https://api.beatleader.com/player/{id}/exists";

    public static Result<BeatLeaderId> TryParse(string? from)
        => PlatformAccountId.TryParse(from).Bind(FromPlatform);

    public static Result<BeatLeaderId> TryCreate(ulong value)
        => PlatformAccountId.TryCreate(value).Bind(FromPlatform);

    private static Result<BeatLeaderId> FromPlatform(PlatformAccountId id)
        => id.Kind is Platform.Steam or Platform.MetaPC or Platform.BeatLeaderNative
            ? Success(new BeatLeaderId(id))
            : Failure<BeatLeaderId>("A native ScoreSaber ID cannot identify a BeatLeader account.");

    public static Task<Result<Maybe<BeatLeaderId>>> CreateAsync(ulong value, HttpClient httpClient)
        => ExistOnRemote(value.ToString(), httpClient)
            .Map(static (exists, id) => exists ? TryCreate(id).AsMaybe() : None, context: value);

    private static Task<Result<bool>> ExistOnRemote(string id, HttpClient httpClient)
        => Try(() => httpClient.GetAsync(VerificationUrl(id)))
            .Map(response => response.IsSuccessStatusCode);

    public static bool TryParse(string? from, out BeatLeaderId id)
        => TryParse(from).TryGetValue(out id);

    public static implicit operator ulong(BeatLeaderId id) => id.PlatformAccountId;
    public static implicit operator BeatLeaderId(SteamId steamId) => new(steamId);
    public static implicit operator BeatLeaderId(MetaPCId metaPCId) => new(metaPCId);
    public static implicit operator BeatLeaderId(BeatLeaderNativeId beatLeaderNativeId) => new(beatLeaderNativeId);

    public override string ToString() => PlatformAccountId.ToString();
}

public class BeatLeaderIdJsonConverter : JsonConverter<BeatLeaderId>
{
    public override BeatLeaderId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => !BeatLeaderId.TryParse(reader.GetString())
                .TryGetValue(out var id, out var error)
                ? throw new JsonException($"Cannot convert to BeatLeaderId: {error}")
                : id,
            JsonTokenType.Number when reader.TryGetUInt64(out var value) => !BeatLeaderId.TryCreate(value)
                .TryGetValue(out var id, out var error)
                ? throw new JsonException($"Cannot convert to BeatLeaderId: {error}")
                : id,
            _ => throw new JsonException("Cannot convert to BeatLeaderId")
        };

    public override void Write(Utf8JsonWriter writer, BeatLeaderId value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString());
}