using System.Linq.Expressions;
using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Database.Models.Server.Guilds;

namespace GuildSaber.Api.Features.Guilds.GuildStats.Http;

public static class GuildStatsMappers
{
    public static Expression<Func<Guild, GuildStatsResponses.GuildStatsResponse>> MapGuildStatsExpression
        => self => new GuildStatsResponses.GuildStatsResponse(
            self.Id,
            self.Members.Count(member => MemberService.ActiveMember.Invoke(member)),
            self.RankedScores.Count
        );
}