using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Types;

public sealed class AccStarAchievement(
    AchievementId id,
    ContextId contextId,
    AchievementInfo info,
    AchievementDiscordBindings discordBindings,
    Xp completionXp,
    AccuracyStar minStar,
    uint requiredPassCount,
    AccuracyStar? maxStar = null
) : PassAchievement(id, contextId, info, discordBindings, completionXp, requiredPassCount)
{
    // Required by EFCore.
    private AccStarAchievement()
        : this(default, default, default, default, default, default, 0) { }

    public AccuracyStar MinStar { get; set; } = minStar;
    public AccuracyStar? MaxStar { get; set; } = maxStar;
}

public class AccStarAchievementConfiguration : IEntityTypeConfiguration<AccStarAchievement>
{
    public void Configure(EntityTypeBuilder<AccStarAchievement> builder)
    {
        builder.Property(x => x.MinStar)
            .HasConversion<float>(from => from, to => AccuracyStar.CreateUnsafe(to))
            .HasColumnName("MinStar");

        builder.Property(x => x.MaxStar)
            .HasConversion<float?>(
                from => from.HasValue ? from.Value.Value : null,
                to => to.HasValue ? AccuracyStar.CreateUnsafe(to.Value) : null)
            .HasColumnName("MaxStar");
    }
}