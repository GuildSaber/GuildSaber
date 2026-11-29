using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Types;

public sealed class XpThresholdAchievement(
    AchievementId id,
    ContextId contextId,
    AchievementInfo info,
    AchievementDiscordBindings discordBindings,
    Xp completionXp,
    Xp requiredXp
) : Achievement(id, contextId, info, discordBindings, completionXp)
{
    private XpThresholdAchievement() : this(default, default, default, default, default, default) { }

    public Xp RequiredXp { get; set; } = requiredXp;
    public CategoryId? RequiredXpCategoryId { get; set; }
}

public class XpThresholdAchievementConfiguration : IEntityTypeConfiguration<XpThresholdAchievement>
{
    public void Configure(EntityTypeBuilder<XpThresholdAchievement> builder)
    {
        builder.Property(x => x.RequiredXp).HasConversion<float>(from => from, to => Xp.CreateUnsafe(to).Value);

        builder.HasOne<Category>().WithMany()
            .HasForeignKey(x => new { x.ContextId, x.RequiredXpCategoryId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id })
            .HasConstraintName("FK_Achievements_RequiredXpCategory")
            .OnDelete(DeleteBehavior.ClientNoAction);
    }
}