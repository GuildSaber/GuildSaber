using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using LegacyCategoryId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingCategory.LegacyCategoryId;
using LegacyLevelId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingLevel.LegacyLevelId;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Types;

public sealed class DiffStarAchievement(
    AchievementId id,
    ContextId contextId,
    AchievementInfo info,
    AchievementDiscordBindings discordBindings,
    Xp completionXp,
    DifficultyStar minStar,
    uint requiredPassCount,
    DifficultyStar? maxStar = null
) : PassAchievement(id, contextId, info, discordBindings, completionXp, requiredPassCount)
{
    // Required by EFCore.
    private DiffStarAchievement()
        : this(default, default, default, default, default, default, 0) { }

    public DifficultyStar MinStar { get; set; } = minStar;
    public DifficultyStar? MaxStar { get; set; } = maxStar;
    public LegacyLevelId? LegacyLevelId { get; init; }
    public LegacyCategoryId? LegacyCategoryId { get; init; }
    public bool SyncLegacyPrerequisite { get; set; }
    public bool SyncLegacyDefinition { get; set; }
}

public class DiffStarAchievementConfiguration : IEntityTypeConfiguration<DiffStarAchievement>
{
    public void Configure(EntityTypeBuilder<DiffStarAchievement> builder)
    {
        builder.HasIndex(x => new { x.ContextId, x.LegacyCategoryId, x.LegacyLevelId }).IsUnique();
        builder.Property(x => x.LegacyLevelId).HasConversion(
            id => id == null ? (int?)null : id.Value.Id, id => id == null ? null : new LegacyLevelId(id.Value));
        builder.Property(x => x.LegacyCategoryId).HasConversion(
            id => id == null ? (int?)null : id.Value.Value, id => id == null ? null : new LegacyCategoryId(id.Value));
        builder.Property(x => x.MinStar)
            .HasConversion<float>(from => from, to => DifficultyStar.CreateUnsafe(to))
            .HasColumnName("MinStar");

        builder.Property(x => x.MaxStar)
            .HasConversion<float?>(
                from => from.HasValue ? from.Value.Value : null,
                to => to.HasValue ? DifficultyStar.CreateUnsafe(to.Value) : null)
            .HasColumnName("MaxStar");
    }
}