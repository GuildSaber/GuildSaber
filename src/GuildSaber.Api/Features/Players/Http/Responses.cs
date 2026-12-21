using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Api.Features.Hardware.Http;

namespace GuildSaber.Api.Features.Players.Http;

public static class PlayerResponses
{
    public record Player(
        PlayerId Id,
        PlayerInfo PlayerInfo,
        PlayerLinkedAccounts PlayerLinkedAccounts,
        PlayerSubscriptionInfo PlayerSubscriptionInfo,
        HardwareResponses.Hmd? Hmd,
        string Platform,
        bool IsManager
    );

    public readonly record struct PlayerInfo(
        string Username,
        string AvatarUrl,
        string Country,
        DateTimeOffset CreatedAt
    );

    /// <param name="SteamId">The linked Steam account, if any.</param>
    /// <param name="MetaPCId">The linked Meta PC account, if any.</param>
    /// <param name="BeatLeaderNativeId">The linked BeatLeader Quest account, if any.</param>
    /// <param name="ScoreSaberNativeId">The linked 19-digit ScoreSaber ID, if known, even when Steam or Meta PC is primary.</param>
    /// <param name="ScoreSaberId">The ScoreSaber ID verified by Cube Community for score imports, if any.</param>
    /// <param name="BeatLeaderId">The linked BeatLeader account, independent of the player's platform IDs.</param>
    /// <param name="DiscordId">The linked Discord account, if any.</param>
    public readonly record struct PlayerLinkedAccounts(
        SteamId? SteamId,
        MetaPCId? MetaPCId,
        BeatLeaderNativeId? BeatLeaderNativeId,
        ScoreSaberNativeId? ScoreSaberNativeId,
        ScoreSaberId? ScoreSaberId,
        BeatLeaderId? BeatLeaderId,
        DiscordId? DiscordId
    );

    public readonly record struct PlayerSubscriptionInfo(
        ESubscriptionTier Tier
    );

    public enum ESubscriptionTier
    {
        None = 0,
        Tier1 = 1,
        Tier2 = 2,
        Tier3 = 3
    }

    public record PlayerExtended(
        Player Player,
        MemberResponses.Member[] Members
    );
}