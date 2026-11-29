using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Types;

public closed class PassAchievement(
    AchievementId id,
    ContextId contextId,
    AchievementInfo info,
    AchievementDiscordBindings discordBindings,
    Xp completionXp,
    uint requiredPassCount
) : Achievement(id, contextId, info, discordBindings, completionXp)
{
    public uint RequiredPassCount { get; set; } = requiredPassCount;
    public Xp? PerPassXp { get; set; }
    public MapPoolCategoryMatch CategoryMatch { get; set; } = MapPoolCategoryMatch.AllMaps;
    public IList<Category> PoolCategories { get; init; } = [];
}

public class PassAchievementConfiguration : IEntityTypeConfiguration<PassAchievement>
{
    private sealed class AchievementPoolCategory
    {
        public ContextId ContextId { get; init; }
        public AchievementId AchievementId { get; init; }
        public CategoryId CategoryId { get; init; }
    }

    public void Configure(EntityTypeBuilder<PassAchievement> builder)
    {
        builder.Property(x => x.PerPassXp)
            .HasConversion<float?>(from => from.HasValue ? (float)from.Value : null,
                to => Xp.CreateUnsafe(to));

        builder.HasMany(x => x.PoolCategories)
            .WithMany()
            .UsingEntity<AchievementPoolCategory>(
                "AchievementPoolCategories",
                join => join.HasOne<Category>().WithMany()
                    .HasForeignKey(x => new { x.ContextId, x.CategoryId })
                    .HasPrincipalKey(x => new { x.ContextId, x.Id })
                    .HasConstraintName("FK_AchievementPoolCategories_Category")
                    .OnDelete(DeleteBehavior.ClientNoAction),
                join => join.HasOne<PassAchievement>().WithMany()
                    .HasForeignKey(x => new { x.ContextId, x.AchievementId })
                    .HasPrincipalKey(x => new { x.ContextId, x.Id }),
                join => join.HasKey(x => new { x.ContextId, x.AchievementId, x.CategoryId }));
    }
}