using Discord;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Api.Features.Players.Http;

namespace GuildSaber.DiscordBot.Core.Extensions;

public static class PlayerExtensions
{
    extension(PlayerResponses.PlayerExtended player)
    {
        public MemberResponses.Member? ActiveMember(GuildId guildId)
            => player.Members.FirstOrDefault(x =>
                x.GuildId == guildId && x.JoinState == MemberResponses.EJoinState.Joined);
    }

    extension(PlayerResponses.Player player)
    {
        public (string Provider, string Url)? LeaderboardProfile => player.PlayerLinkedAccounts switch
        {
            { BeatLeaderId: { } id } => ("BeatLeader", $"https://beatleader.com/u/{id}"),
            { ScoreSaberId: { } id } => ("ScoreSaber", $"https://scoresaber.com/u/{id}"),
            _ => null
        };

        public string ProfileLink
        {
            get
            {
                var name = Format.Sanitize(player.PlayerInfo.Username.ReplaceLineEndings(" "));

                return player.LeaderboardProfile is { } profile ? $"[{name}](<{profile.Url}>)" : name;
            }
        }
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