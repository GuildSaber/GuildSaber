using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Profiles;

public sealed class MemberProfileItem
{
    public GuildId GuildId { get; init; }
    public ContextId ContextId { get; init; }
    public PlayerId PlayerId { get; init; }
    public int Position { get; init; }

    public AchievementId? AchievementId { get; set; }
    public AchievementLineId? LineId { get; set; }
}

public sealed class MemberProfileItemConfiguration : IEntityTypeConfiguration<MemberProfileItem>
{
    public void Configure(EntityTypeBuilder<MemberProfileItem> builder)
    {
        builder.HasKey(x => new { x.GuildId, x.ContextId, x.PlayerId, x.Position });
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_MemberProfileItems_Position", "\"Position\" >= 0");
            table.HasCheckConstraint("CK_MemberProfileItems_Target",
                "(\"AchievementId\" IS NULL) <> (\"LineId\" IS NULL)");
        });

        builder.HasOne<ContextMember>()
            .WithMany(x => x.ProfileItems)
            .HasForeignKey(x => new { x.GuildId, x.ContextId, x.PlayerId });

        builder.HasOne<Achievement>()
            .WithMany()
            .HasForeignKey(x => new { x.ContextId, x.AchievementId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id })
            .HasConstraintName("FK_MemberProfileItems_Achievement")
            .OnDelete(DeleteBehavior.ClientNoAction);

        builder.HasOne<AchievementLine>()
            .WithMany()
            .HasForeignKey(x => new { x.ContextId, x.LineId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id })
            .HasConstraintName("FK_MemberProfileItems_Line")
            .OnDelete(DeleteBehavior.ClientNoAction);
    }
}