using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Prerequisites;

public sealed class AchievementPrerequisite
{
    public ContextId ContextId { get; init; }
    public AchievementPrerequisiteGroupId GroupId { get; init; }
    public AchievementId RequiredAchievementId { get; init; }
}

public sealed class AchievementPrerequisiteConfiguration : IEntityTypeConfiguration<AchievementPrerequisite>
{
    public void Configure(EntityTypeBuilder<AchievementPrerequisite> builder)
    {
        builder.HasKey(x => new { x.ContextId, x.GroupId, x.RequiredAchievementId });

        builder.HasOne<AchievementPrerequisiteGroup>()
            .WithMany(x => x.Prerequisites)
            .HasForeignKey(x => new { x.ContextId, x.GroupId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id });

        builder.HasOne<Achievement>()
            .WithMany()
            .HasForeignKey(x => new { x.ContextId, x.RequiredAchievementId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id })
            .HasConstraintName("FK_AchievementPrerequisites_RequiredAchievement")
            .OnDelete(DeleteBehavior.ClientNoAction);
    }
}