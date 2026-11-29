using System.Collections.Immutable;
using System.Linq;
using static GuildSaber.Api.Features.Guilds.Http.GuildResponses;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;
using static GuildSaber.Api.Features.Guilds.Members.ContextStats.Http.ContextStatResponses;
using static GuildSaber.Api.Features.Players.Http.PlayerResponses;

namespace GuildSaber.Mod.Features.GuildSaber.Runtime;

public sealed record GuildSaberSnapshot
{
    internal GuildSaberSnapshot(PlayerExtended playerExtended, ImmutableArray<GuildExtended> availableGuilds,
                                GuildId guildId, ContextId contextId, MemberAchievementProgress progress,
                                MemberContextStat stats)
    {
        PlayerExtended = playerExtended;
        AvailableGuilds = availableGuilds;
        CurrentGuildExtended = availableGuilds.First(guild => guild.Guild.Id == guildId);
        CurrentContext = CurrentGuildExtended.Contexts.First(context => context.Id == contextId);
        AchievementProgress = progress;
        ContextStats = stats;
    }

    public PlayerExtended PlayerExtended { get; internal init; }
    public PlayerId PlayerId => PlayerExtended.Player.Id;
    public ImmutableArray<GuildExtended> AvailableGuilds { get; }
    public GuildExtended CurrentGuildExtended { get; }
    public GuildContext CurrentContext { get; }
    public ContextId CurrentContextId => CurrentContext.Id;
    public string GuildContextName => $"{CurrentGuildExtended.Guild.Info.Name} ({CurrentContext.Info.Name})";
    public MemberAchievementProgress AchievementProgress { get; internal init; }
    public MemberContextStat ContextStats { get; internal init; }
}