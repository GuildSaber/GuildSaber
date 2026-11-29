using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;

public sealed class AchievementLineCheckpoint
{
    public ContextId ContextId { get; init; }
    public AchievementLineId LineId { get; init; }
    public AchievementId AchievementId { get; init; }

    public int Position { get; set; }
}

public sealed class AchievementLineCheckpointConfiguration : IEntityTypeConfiguration<AchievementLineCheckpoint>
{
    public void Configure(EntityTypeBuilder<AchievementLineCheckpoint> builder)
    {
        builder.HasKey(x => new { x.ContextId, x.LineId, x.AchievementId });
        // The migration checks position uniqueness at commit so tracked checkpoints can swap positions.
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_AchievementLineCheckpoints_Position", "\"Position\" >= 0"));

        builder.HasOne<AchievementLine>()
            .WithMany(x => x.Checkpoints)
            .HasForeignKey(x => new { x.ContextId, x.LineId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id });

        builder.HasOne<Achievement>()
            .WithMany()
            .HasForeignKey(x => new { x.ContextId, x.AchievementId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id })
            .HasConstraintName("FK_AchievementLineCheckpoints_Achievement")
            .OnDelete(DeleteBehavior.ClientNoAction);
    }
}