using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Guilds.Members.Http;

public static class MemberRequests
{
    public const MemberResponses.EPermission TeamRoles = MemberResponses.EPermission.RankingTeam
                                                         | MemberResponses.EPermission.ScoringTeam
                                                         | MemberResponses.EPermission.MemberTeam;

    /// <param name="Search">Part of a player name, or # followed by an exact player ID. Omit for all names.</param>
    /// <param name="StaffOnly">Limit results to leaders and team members. Defaults to false.</param>
    public readonly record struct Filters(
        [property: FromQuery(Name = "search"), StringLength(100), RegularExpression(@"[^\x00]*")] string? Search = null,
        [property: FromQuery(Name = "staffOnly")] bool StaffOnly = false);

    /// <param name="Search">Part of a banned player's name, or # followed by an exact player ID. Omit for all bans.</param>
    public readonly record struct BanFilters(
        [property: FromQuery(Name = "search"), StringLength(100),
                   RegularExpression(@"[^\x00]*")] string? Search = null);

    /// <param name="Search">Part of a player or moderator name, or # followed by an exact player ID. Omit for all entries.</param>
    public readonly record struct HistoryFilters(
        [property: FromQuery(Name = "search"), StringLength(100),
                   RegularExpression(@"[^\x00]*")] string? Search = null);

    public enum EHistorySorters
    {
        CreatedAt,
        PlayerName,
        ModeratorName
    }

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Leave), "Leave")]
    [JsonDerivedType(typeof(Withdraw), "Withdraw")]
    public closed record DepartGuild
    {
        /// <param name="ExpectedEditedAt">The active membership's edit time when the player chose to leave.</param>
        public sealed record Leave([property: JsonRequired] DateTimeOffset ExpectedEditedAt) : DepartGuild;

        /// <param name="ExpectedEditedAt">The pending membership's edit time when the player chose to withdraw.</param>
        public sealed record Withdraw([property: JsonRequired] DateTimeOffset ExpectedEditedAt) : DepartGuild;
    }

    /// <param name="ExpectedRoles">Team roles shown when editing started. A stale selection returns 409.</param>
    /// <param name="Roles">
    /// Replace the member's team roles with this combination of RankingTeam, ScoringTeam and MemberTeam.
    /// Use None to remove all team roles. Both fields exclude GuildLeader.
    /// </param>
    /// <param name="ExpectedEditedAt">When supplied, reject changes if the membership changed since selection.</param>
    public sealed record SetMemberRoles(
        [property: JsonRequired] MemberResponses.EPermission ExpectedRoles,
        [property: JsonRequired] MemberResponses.EPermission Roles,
        DateTimeOffset? ExpectedEditedAt = null);

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(Kick), "Kick")]
    [JsonDerivedType(typeof(Ban), "Ban")]
    [JsonDerivedType(typeof(BanApplicant), "BanApplicant")]
    [JsonDerivedType(typeof(Unban), "Unban")]
    public closed record ModerateMember
    {
        /// <param name="ExpectedEditedAt">The active membership's last edit time when selected.</param>
        /// <param name="Reason">Optional explanation shared with the removed player.</param>
        public sealed record Kick(
            [property: JsonRequired] DateTimeOffset ExpectedEditedAt,
            [property: StringLength(1000), RegularExpression(@"[^\x00]*")] string? Reason = null) : ModerateMember;

        /// <param name="ExpectedEditedAt">The active membership's last edit time when selected.</param>
        /// <param name="Reason">Optional explanation shared with the banned player.</param>
        public sealed record Ban(
            [property: JsonRequired] DateTimeOffset ExpectedEditedAt,
            [property: StringLength(1000), RegularExpression(@"[^\x00]*")] string? Reason = null) : ModerateMember;

        /// <param name="ApplicationId">The exact pending application to close with a ban.</param>
        /// <param name="Reason">Optional explanation shared with the applicant.</param>
        public sealed record BanApplicant(
            [property: JsonRequired] GuildApplicationId ApplicationId,
            [property: StringLength(1000), RegularExpression(@"[^\x00]*")] string? Reason = null) : ModerateMember;

        /// <param name="ExpectedEditedAt">The edit time of the ban to lift. The player can then join or apply again.</param>
        public sealed record Unban([property: JsonRequired] DateTimeOffset ExpectedEditedAt) : ModerateMember;
    }

    /// <param name="Introduction">
    /// Optional introduction for this guild's reviewers. Omit for no introduction. Ignored for immediate admission.
    /// </param>
    public sealed record JoinGuild(
        [property: StringLength(1000), RegularExpression(@"[^\x00]*")] string? Introduction = null);

    /// <param name="Accept">True to admit the applicant, false to refuse this application.</param>
    /// <param name="Reason">Optional reason shown to the applicant on refusal. Omit when accepting.</param>
    public sealed record ReviewGuildApplication(
        [property: JsonRequired] bool Accept,
        [property: StringLength(1000), RegularExpression(@"[^\x00]*")] string? Reason = null);

    public enum EMemberSorters
    {
        PlayerId = 0,
        JoinState = 1,
        CreatedAt = 2,
        EditedAt = 3,
        Permissions = 4,
        PlayerName = 5
    }
}