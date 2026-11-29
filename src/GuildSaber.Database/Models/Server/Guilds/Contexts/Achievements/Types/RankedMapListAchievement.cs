using GuildSaber.Database.Models.Server.RankedMaps;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Types;

public sealed class RankedMapListAchievement(
    AchievementId id,
    ContextId contextId,
    AchievementInfo info,
    AchievementDiscordBindings discordBindings,
    Xp completionXp,
    uint requiredPassCount
) : PassAchievement(id, contextId, info, discordBindings, completionXp, requiredPassCount)
{
    // Required by EFCore.
    private RankedMapListAchievement()
        : this(default, default, default, default, default, 0) { }

    public IList<RankedMap> RankedMaps { get; set; } = [];
}

public class RankedMapListAchievementConfiguration : IEntityTypeConfiguration<RankedMapListAchievement>
{
    private sealed class AchievementRankedMap
    {
        public ContextId ContextId { get; init; }
        public AchievementId AchievementId { get; init; }
        public RankedMapId RankedMapId { get; init; }
    }

    public void Configure(EntityTypeBuilder<RankedMapListAchievement> builder)
        => builder.HasMany(x => x.RankedMaps)
            .WithMany(x => x.Achievements)
            .UsingEntity<AchievementRankedMap>(
                "AchievementRankedMaps",
                join => join.HasOne<RankedMap>().WithMany()
                    .HasForeignKey(x => new { x.ContextId, x.RankedMapId })
                    .HasPrincipalKey(x => new { x.ContextId, x.Id }),
                join => join.HasOne<RankedMapListAchievement>().WithMany()
                    .HasForeignKey(x => new { x.ContextId, x.AchievementId })
                    .HasPrincipalKey(x => new { x.ContextId, x.Id }),
                join => join.HasKey(x => new { x.ContextId, x.AchievementId, x.RankedMapId }));
}