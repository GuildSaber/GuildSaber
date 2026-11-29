using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;

/// <remarks>
/// Each achievement line already references its owning <see cref="Context"/>. A main-line foreign
/// key on the context would create a dependency cycle when EF deletes both tracked entities.
/// A separate selection row references both and lets EF switch the main line with a single update.
/// </remarks>
public sealed class ContextMainAchievementLine
{
    public ContextId ContextId { get; init; }
    public AchievementLineId LineId { get; set; }
}

public sealed class ContextMainAchievementLineConfiguration : IEntityTypeConfiguration<ContextMainAchievementLine>
{
    public void Configure(EntityTypeBuilder<ContextMainAchievementLine> builder)
    {
        builder.HasKey(x => x.ContextId);
        builder.HasOne<Context>()
            .WithOne(x => x.MainAchievementLine)
            .HasForeignKey<ContextMainAchievementLine>(x => x.ContextId);

        builder.HasOne<AchievementLine>()
            .WithMany()
            .HasForeignKey(x => new { x.ContextId, x.LineId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id });
    }
}
