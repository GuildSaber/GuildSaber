using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace GuildSaber.Database.Models.DiscordBot.FlexHistories;

/// <summary>
/// Represents a snapshot of a player's flex history for a specific guild context at a point in time.
/// </summary>
public class FlexHistory
{
    public FlexHistoryId Id { get; init; }
    public required PlayerId PlayerId { get; init; }
    public required GuildId GuildId { get; init; }
    public required ContextId ContextId { get; init; }

    public required DateTimeOffset Timestamp { get; set; }

    public AchievementId? GlobalAchievementId { get; set; }

    /// <summary>The earned achievements at the time of this flex. Null for snapshots taken before these were recorded.</summary>
    public AchievementId[]? EarnedAchievementIds { get; init; }

    public IList<FlexHistoryAchievementStat> AchievementStats { get; set; } = [];
    public IList<FlexHistoryPointStat> PointStats { get; set; } = [];

    public readonly record struct FlexHistoryId(long Value)
    {
        public static implicit operator long(FlexHistoryId id) => id.Value;
        public override string ToString() => Value.ToString();
    }
}

public class FlexHistoryConfiguration : IEntityTypeConfiguration<FlexHistory>
{
    public void Configure(EntityTypeBuilder<FlexHistory> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, value => new FlexHistory.FlexHistoryId(value))
            .ValueGeneratedOnAdd();

        builder.Property(x => x.PlayerId).HasConversion(id => id.Value, value => new PlayerId(value));
        builder.Property(x => x.GuildId).HasConversion(id => id.Value, value => new GuildId(value));
        builder.Property(x => x.ContextId).HasConversion(id => id.Value, value => new ContextId(value));
        builder.Property(x => x.GlobalAchievementId).HasConversion(
            id => id.HasValue ? id.Value.Value : (int?)null,
            value => value.HasValue ? new AchievementId(value.Value) : null);
        builder.PrimitiveCollection(x => x.EarnedAchievementIds).ElementType()
            .HasConversion(new ValueConverter<AchievementId, int>(id => id.Value, value => new AchievementId(value)));

        builder.HasMany(x => x.AchievementStats)
            .WithOne()
            .HasForeignKey(x => x.FlexHistoryId);

        builder.HasMany(x => x.PointStats)
            .WithOne()
            .HasForeignKey(x => x.FlexHistoryId);

        builder.HasIndex(x => new { x.PlayerId, x.GuildId, x.ContextId, x.Timestamp });
        builder.HasIndex(x => new { x.GuildId, x.ContextId, x.Timestamp });
    }
}