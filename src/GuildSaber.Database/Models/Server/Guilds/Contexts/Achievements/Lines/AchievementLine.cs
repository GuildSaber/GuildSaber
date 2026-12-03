using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using LegacyCategoryId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingCategory.LegacyCategoryId;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;

public sealed class AchievementLine
{
    public AchievementLineId Id { get; init; }
    public ContextId ContextId { get; init; }

    public required string Name { get; set; }
    public LegacyCategoryId? LegacyCategoryId { get; init; }
    public bool SyncLegacyCheckpoints { get; set; }
    public IList<AchievementLineCheckpoint> Checkpoints { get; init; } = [];
}

public sealed class AchievementLineConfiguration : IEntityTypeConfiguration<AchievementLine>
{
    public void Configure(EntityTypeBuilder<AchievementLine> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.ContextId, x.Id });
        builder.HasIndex(x => new { x.ContextId, x.LegacyCategoryId }).IsUnique();
        builder.Property(x => x.LegacyCategoryId).HasConversion(
            id => id == null ? (int?)null : id.Value.Value,
            id => id == null ? null : new LegacyCategoryId(id.Value));
        builder.Property(x => x.Id).HasConversion(id => id.Value, value => new AchievementLineId(value))
            .ValueGeneratedOnAdd();
        builder.Property(x => x.Name).HasMaxLength(64);
        builder.Property(x => x.SyncLegacyCheckpoints).HasDefaultValue(false);

        builder.HasOne<Context>()
            .WithMany(x => x.AchievementLines)
            .HasForeignKey(x => x.ContextId);
    }
}