using System.Security.Claims;
using System.Text.Json;
using CSharpFunctionalExtensions;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.StrongTypes;
using static GuildSaber.Database.Models.Server.Players.PlayerLinkedAccounts;

namespace GuildSaber.Api.Features.Auth.CubeCommunity;

internal sealed record CubeCommunityIdentity(
    CubeCommunityId Subject,
    string? Username,
    string? AvatarUrl,
    PlayerLinkedAccounts Accounts,
    Player.EPlatform Platform,
    SteamId? VerifiedSteamId)
{
    private readonly record struct LinkedAccount(string Provider, string Id);
    private readonly record struct GameAccount(string Platform, string Id);

    public PlayerLinkedAccounts ResolveAccounts(PlayerLinkedAccounts previous)
    {
        var accounts = previous with
        {
            SteamId = Accounts.SteamId ?? previous.SteamId,
            SteamIdSource = Accounts.SteamId is null ? previous.SteamIdSource : EPlatformSource.CubeCommunity,
            MetaPCId = Accounts.MetaPCId ?? previous.MetaPCId,
            MetaPCIdSource = Accounts.MetaPCId is null ? previous.MetaPCIdSource : EPlatformSource.CubeCommunity,
            ScoreSaberNativeId = Accounts.ScoreSaberNativeId ?? previous.ScoreSaberNativeId,
            ScoreSaberId = Accounts.ScoreSaberId ?? previous.ScoreSaberId,
            BeatLeaderId = Accounts.BeatLeaderId ?? previous.BeatLeaderId,
            DiscordId = Accounts.DiscordId ?? previous.DiscordId
        };

        var sameProfile = accounts.BeatLeaderId is not null && accounts.BeatLeaderId == previous.BeatLeaderId;

        return accounts.ResolvePlatforms(
            sameProfile && previous.SteamIdSource == EPlatformSource.BeatLeader ? previous.SteamId : null,
            sameProfile && previous.MetaPCIdSource == EPlatformSource.BeatLeader ? previous.MetaPCId : null,
            sameProfile ? previous.BeatLeaderNativeId : null);
    }

    public static Result<CubeCommunityIdentity, SignInError> TryParse(ClaimsPrincipal principal)
        => CubeCommunityId.TryParse(principal.FindFirstValue("sub"))
            .MapError(_ => (SignInError)new SignInError.InvalidIdentity())
            .Bind(subject => ReadAccounts(principal, subject));

    private static Result<CubeCommunityIdentity, SignInError> ReadAccounts(
        ClaimsPrincipal principal, CubeCommunityId subject)
    {
        if (principal.FindFirstValue("linked_accounts") is not { } json)
            return new SignInError.InvalidIdentity();

        List<LinkedAccount>? accounts;
        GameAccount? game;

        try
        {
            accounts = JsonSerializer.Deserialize<List<LinkedAccount>>(json, JsonSerializerOptions.Web);
            game = principal.FindFirstValue("game_account") is { Length: > 0 } account
                ? JsonSerializer.Deserialize<GameAccount?>(account, JsonSerializerOptions.Web)
                : null;
        }
        catch (JsonException)
        {
            return new SignInError.InvalidIdentity();
        }

        if (accounts is null || game is { } supplied
            && (string.IsNullOrWhiteSpace(supplied.Platform) || string.IsNullOrWhiteSpace(supplied.Id)))
            return new SignInError.InvalidIdentity();

        var ids = new Dictionary<string, string>(accounts.Count, StringComparer.Ordinal);

        foreach (var account in accounts)
        {
            if (account is not { Provider.Length: > 0, Id.Length: > 0 })
                return new SignInError.InvalidIdentity();
            if (!ids.TryAdd(account.Provider, account.Id) && ids[account.Provider] != account.Id)
                return new SignInError.ConflictingLinks();
        }

        if (principal.FindFirstValue("discord_id") is { } discord
            && !ids.TryAdd("discord", discord) && ids["discord"] != discord)
            return new SignInError.ConflictingLinks();

        if (!ParseId(ids, "beatleader", BeatLeaderId.TryParse, out var beatLeader)
            || !ParseId(ids, "scoresaber", ScoreSaberId.TryParse, out var scoreSaber)
            || !ParseId(ids, "steam", SteamId.TryParse, out var linkedSteam)
            || !ParseId(ids, "discord", DiscordId.TryParse, out var discordId))
            return new SignInError.InvalidIdentity();

        var steam = linkedSteam;

        if (game is { Platform: "steam" } steamAccount)
        {
            if (!IsCanonicalId(steamAccount.Id) || !SteamId.TryParse(steamAccount.Id).TryGetValue(out var gameSteam))
                return new SignInError.InvalidIdentity();

            steam ??= gameSteam;
        }

        if (game is { Platform: "oculus" } oculusAccount && !IsCanonicalId(oculusAccount.Id))
            return new SignInError.InvalidIdentity();

        if (beatLeader is null && scoreSaber is null)
            return new SignInError.GameAccountRequired();

        var beatLeaderNative = beatLeader?.PlatformAccountId.BeatLeaderNativeId;
        var scoreSaberNative = scoreSaber?.PlatformAccountId.ScoreSaberNativeId;
        var meta = game is { Platform: "oculus" } oculus && MetaPCId.TryParse(oculus.Id).TryGetValue(out var metaId)
            ? (MetaPCId?)metaId
            : null;
        var platform = game?.Platform switch
        {
            "steam" => Player.EPlatform.Steam,
            "oculus" when meta is not null => Player.EPlatform.MetaPC,
            "oculus" when beatLeaderNative is not null && game?.Id == beatLeaderNative.ToString()
                => Player.EPlatform.MetaNative,
            _ => Player.EPlatform.Unknown
        };

        var name = principal.FindFirstValue("name") ?? principal.FindFirstValue("preferred_username");

        return new CubeCommunityIdentity(subject, string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            GetAvatarUrl(principal.FindFirstValue("picture")),
            new PlayerLinkedAccounts(steam, meta, beatLeaderNative, scoreSaberNative, scoreSaber, beatLeader,
                discordId),
            platform, linkedSteam);
    }

    private static bool IsCanonicalId(string value)
        => value is { Length: > 0 } && value[0] != '0' && !value.AsSpan().ContainsAnyExceptInRange('0', '9');

    private static bool ParseId<T>(
        Dictionary<string, string> ids, string provider, Func<string, Result<T>> parse, out T? id) where T : struct
    {
        id = null;
        if (!ids.TryGetValue(provider, out var value)) return true;

        if (!IsCanonicalId(value) || !parse(value).TryGetValue(out var parsed))
            return false;

        id = parsed;
        return true;
    }

    private static string? GetAvatarUrl(string? picture)
        => Uri.TryCreate(picture, UriKind.Absolute, out var uri)
           && uri is
           {
               Scheme: "https", IsDefaultPort: true,
               UserInfo.Length: 0, Host: "cube.community"
                                         or "cdn.cube.community"
                                         or "cdn.discordapp.com"
                                         or "cdn.assets.beatleader.xyz"
                                         or "cdn.assets.beatleader.com"
                                         or "avatars.akamai.steamstatic.com"
                                         or "cdn.scoresaber.com" or "cdn.beatleader.com"
                                         or "cdn.beatleader.xyz"
                                         or "avatars.steamstatic.com"
           }
            ? uri.AbsoluteUri
            : null;
}