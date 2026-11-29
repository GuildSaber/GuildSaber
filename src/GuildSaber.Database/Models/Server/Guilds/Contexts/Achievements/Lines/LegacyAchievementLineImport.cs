using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using LegacyCategoryId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingCategory.LegacyCategoryId;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;

/// <summary>Records that an importer-owned line has been initialized.</summary>
/// <remarks>Survives deletion of the line and its achievements. Legacy category zero identifies the main line.</remarks>
public sealed class LegacyAchievementLineImport
{
    public ContextId ContextId { get; init; }
    public LegacyCategoryId LegacyCategoryId { get; init; }
}

public sealed class LegacyAchievementLineImportConfiguration : IEntityTypeConfiguration<LegacyAchievementLineImport>
{
    public void Configure(EntityTypeBuilder<LegacyAchievementLineImport> builder)
    {
        builder.HasKey(x => new { x.ContextId, x.LegacyCategoryId });
        builder.Property(x => x.LegacyCategoryId).HasConversion(id => id.Value, id => new LegacyCategoryId(id));
        builder.HasOne<Context>().WithMany().HasForeignKey(x => x.ContextId);
    }
}