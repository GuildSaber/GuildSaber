using GuildSaber.Database.Models.Server.Guilds.Achievements;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Members;

public class MemberAchievementStat
{
    public GuildId GuildId { get; init; }
    public ContextId ContextId { get; init; }
    public PlayerId PlayerId { get; init; }
    public AchievementId AchievementId { get; init; }

    public bool IsEarned { get; set; }

    /// <summary>
    /// The number of qualifying ranked maps passed. Null when there are no qualifying passes.
    /// </summary>
    public int? PassCount { get; set; }

    public Achievement Achievement { get; set; } = null!;
}

public class MemberAchievementStatConfiguration : IEntityTypeConfiguration<MemberAchievementStat>
{
    public void Configure(EntityTypeBuilder<MemberAchievementStat> builder)
    {
        builder.HasKey(x => new { x.GuildId, x.ContextId, x.PlayerId, x.AchievementId });
        builder.HasIndex(x => new { x.ContextId, x.PlayerId });

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_MemberAchievementStats_PassCount", "\"PassCount\" > 0");
            table.HasCheckConstraint("CK_MemberAchievementStats_HasProgress",
                "\"IsEarned\" OR \"PassCount\" IS NOT NULL");
        });

        builder.HasOne(x => x.Achievement)
            .WithMany()
            .HasForeignKey(x => new { x.ContextId, x.AchievementId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id });
    }
}