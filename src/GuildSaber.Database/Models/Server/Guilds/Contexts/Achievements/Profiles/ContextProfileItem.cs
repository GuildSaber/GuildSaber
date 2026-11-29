using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Profiles;

public sealed class ContextProfileItem
{
    public ContextId ContextId { get; init; }
    public int Position { get; init; }

    public AchievementId? AchievementId { get; set; }
    public AchievementLineId? LineId { get; set; }
}

public sealed class ContextProfileItemConfiguration : IEntityTypeConfiguration<ContextProfileItem>
{
    public void Configure(EntityTypeBuilder<ContextProfileItem> builder)
    {
        builder.HasKey(x => new { x.ContextId, x.Position });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ContextProfileItems_Position", "\"Position\" >= 0");
            table.HasCheckConstraint("CK_ContextProfileItems_Target",
                "(\"AchievementId\" IS NULL) <> (\"LineId\" IS NULL)");
        });

        builder.HasOne<Context>()
            .WithMany(x => x.ProfileItems)
            .HasForeignKey(x => x.ContextId);

        builder.HasOne<Achievement>()
            .WithMany()
            .HasForeignKey(x => new { x.ContextId, x.AchievementId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id })
            .HasConstraintName("FK_ContextProfileItems_Achievement")
            .OnDelete(DeleteBehavior.ClientNoAction);

        builder.HasOne<AchievementLine>()
            .WithMany()
            .HasForeignKey(x => new { x.ContextId, x.LineId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id })
            .HasConstraintName("FK_ContextProfileItems_Line")
            .OnDelete(DeleteBehavior.ClientNoAction);
    }
}