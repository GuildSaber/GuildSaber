using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Prerequisites;

public sealed class AchievementPrerequisiteGroup
{
    public AchievementPrerequisiteGroupId Id { get; init; }
    public ContextId ContextId { get; init; }
    public AchievementId AchievementId { get; init; }

    public int RequiredCount { get; set; }
    public bool IsLegacyImport { get; init; }
    public IList<AchievementPrerequisite> Prerequisites { get; init; } = [];
}

public sealed class AchievementPrerequisiteGroupConfiguration
    : IEntityTypeConfiguration<AchievementPrerequisiteGroup>
{
    public void Configure(EntityTypeBuilder<AchievementPrerequisiteGroup> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.ContextId, x.Id });
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, value => new AchievementPrerequisiteGroupId(value))
            .ValueGeneratedOnAdd();
        builder.Property(x => x.IsLegacyImport).HasDefaultValue(false);

        builder.ToTable(table => table.HasCheckConstraint(
            "CK_AchievementPrerequisiteGroups_RequiredCount", "\"RequiredCount\" > 0"));

        builder.HasOne<Achievement>()
            .WithMany(x => x.PrerequisiteGroups)
            .HasForeignKey(x => new { x.ContextId, x.AchievementId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id });
    }
}