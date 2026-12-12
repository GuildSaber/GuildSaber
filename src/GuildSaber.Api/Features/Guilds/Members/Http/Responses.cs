namespace GuildSaber.Api.Features.Guilds.Members.Http;

public static class MemberResponses
{
    public sealed record GuildApplication(
        GuildApplicationId Id,
        GuildId GuildId,
        PlayerId PlayerId,
        string PlayerName,
        string? Introduction,
        DateTimeOffset SubmittedAt);

    public sealed record ModerationEntry(
        PlayerId PlayerId,
        string PlayerName,
        PlayerId ModeratorId,
        string ModeratorName,
        EModerationAction Action,
        DateTimeOffset CreatedAt,
        string? Reason);

    public enum EModerationAction : byte
    {
        Kick = 1,
        Ban = 2,
        BanApplicant = 3,
        Unban = 4
    }

    public record Member(
        PlayerId PlayerId,
        GuildId GuildId,
        DateTimeOffset InitializedAt,
        DateTimeOffset EditedAt,
        EPermission Permissions,
        EJoinState JoinState,
        int Priority,
        string? GuildName = null,
        string? PlayerName = null
    );

    public enum EJoinState
    {
        None = 0,
        Joined = 1 << 0,
        Requested = 1 << 1,
        Invited = 1 << 2,
        Refused = 1 << 3,
        Banned = 1 << 4
    }

    [Flags]
    public enum EPermission
    {
        None = 0,
        GuildLeader = 1 << 0,
        RankingTeam = 1 << 1,
        ScoringTeam = 1 << 2,
        MemberTeam = 1 << 3
    }
}