using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.Guilds.Members;

namespace GuildSaber.Api.Features.Guilds.Members.Http;

public static class MemberMappers
{
    public static Expression<Func<GuildApplication, MemberResponses.GuildApplication>> MapApplicationExpression
        => application => new MemberResponses.GuildApplication(
            application.Id,
            application.GuildId,
            application.PlayerId,
            application.Member.Player.Info.Username,
            application.Introduction,
            application.SubmittedAt);

    public static Expression<Func<GuildModerationEntry, MemberResponses.ModerationEntry>> MapModerationEntryExpression
        => entry => new MemberResponses.ModerationEntry(
            entry.PlayerId,
            entry.Player.Info.Username,
            entry.ModeratorId,
            entry.Moderator.Info.Username,
            (MemberResponses.EModerationAction)entry.Action,
            entry.CreatedAt,
            entry.Reason);

    public static Expression<Func<Member, MemberResponses.Member>> MapMemberExpression
        => self => new MemberResponses.Member(
            self.PlayerId,
            self.GuildId,
            self.CreatedAt,
            self.EditedAt,
            self.Permissions.Map(),
            self.JoinState.Map(),
            self.Priority,
            GuildName: null,
            PlayerName: self.Player.Info.Username
        );

    public static MemberResponses.Member Map(this Member self)
        => new(
            self.PlayerId,
            self.GuildId,
            self.CreatedAt,
            self.EditedAt,
            self.Permissions.Map(),
            self.JoinState.Map(),
            self.Priority
        );

    public static MemberResponses.EJoinState Map(this Member.EJoinState self)
        => self switch
        {
            Member.EJoinState.None => MemberResponses.EJoinState.None,
            Member.EJoinState.Joined => MemberResponses.EJoinState.Joined,
            Member.EJoinState.Requested => MemberResponses.EJoinState.Requested,
            Member.EJoinState.Invited => MemberResponses.EJoinState.Invited,
            Member.EJoinState.Refused => MemberResponses.EJoinState.Refused,
            Member.EJoinState.Banned => MemberResponses.EJoinState.Banned,
            _ => throw new ArgumentOutOfRangeException(nameof(self), self, null)
        };

    public static MemberResponses.EPermission Map(this EPermission self) => (MemberResponses.EPermission)self;
}