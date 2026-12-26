using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.RankedScores;

/// <summary>One pending rank refresh per map, covering every point.</summary>
public sealed record PendingMapRank(RankedMapId RankedMapId, DateTimeOffset QueuedAt);

public sealed class PendingMapRankConfiguration : IEntityTypeConfiguration<PendingMapRank>
{
    public void Configure(EntityTypeBuilder<PendingMapRank> builder)
    {
        // Avoid locking the parent row while scoring. A removed map has no ranks left to refresh.
        builder.HasKey(x => x.RankedMapId);
        builder.Property(x => x.RankedMapId)
            .HasConversion(x => x.Value, x => new RankedMapId(x))
            .ValueGeneratedNever();
        builder.HasIndex(x => new { x.QueuedAt, x.RankedMapId });
    }
}