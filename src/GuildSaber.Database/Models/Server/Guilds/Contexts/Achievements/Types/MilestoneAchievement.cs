namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Types;

public sealed class MilestoneAchievement(
    AchievementId id,
    ContextId contextId,
    AchievementInfo info,
    AchievementDiscordBindings discordBindings,
    Xp completionXp
) : Achievement(id, contextId, info, discordBindings, completionXp)
{
    private MilestoneAchievement() : this(default, default, default, default, default) { }
}