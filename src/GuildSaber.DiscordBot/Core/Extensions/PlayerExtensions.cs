using Discord;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Api.Features.Players.Http;

namespace GuildSaber.DiscordBot.Core.Extensions;

public static class PlayerExtensions
{
    extension(MemberResponses.Member member)
    {
        // Legacy guild creators can hold leadership without an explicit Joined state.
        public bool IsActive => member.JoinState == MemberResponses.EJoinState.Joined ||
                                member.JoinState == MemberResponses.EJoinState.None &&
                                member.Permissions.HasFlag(MemberResponses.EPermission.GuildLeader);
    }

    extension(PlayerResponses.PlayerExtended player)
    {
        public MemberResponses.Member? ActiveMember(GuildId guildId)
            => player.Members.FirstOrDefault(x => x.GuildId == guildId && x.IsActive);
    }

    extension(ContainerBuilder self)
    {
        public ContainerBuilder WithRequester(PlayerResponses.Player? player, string label = "Requested by")
            => player is null
                ? self
                : self.WithTextDisplay($"-# {label} " +
                                       (player.PlayerLinkedAccounts.DiscordId is { } discordId
                                           ? $"<@{discordId}>"
                                           : Format.Sanitize(player.PlayerInfo.Username)));
    }
}