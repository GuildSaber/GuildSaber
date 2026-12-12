using GuildSaber.Database.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using LegacyCategoryId = GuildSaber.Common.Services.LegacyGuildSaber.Models.Responses.RankingCategory.LegacyCategoryId;

namespace GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;

public class Category
{
    public CategoryId Id { get; init; }
    public ContextId ContextId { get; init; }
    public GuildId GuildId { get; init; }
    public CategoryId? SourceCategoryId { get; init; }
    public LegacyCategoryId? LegacyCategoryId { get; set; }

    public CategoryInfo Info { get; set; }

    public Context Context { get; init; } = null!;
}

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(from => from.Value, to => new CategoryId(to))
            .ValueGeneratedOnAdd();

        builder.ComplexProperty(x => x.Info).Configure(new CategoryInfoConfiguration());
        builder.Property(x => x.LegacyCategoryId)
            .HasConversion(from => from.HasValue ? from.Value.Value : (int?)null,
                to => to.HasValue ? new LegacyCategoryId(to.Value) : null);
        builder.HasIndex(x => new { x.ContextId, x.LegacyCategoryId }).IsUnique();
        builder.HasIndex(x => new { x.ContextId, x.SourceCategoryId }).IsUnique();
        builder.HasOne<Category>().WithMany()
            .HasForeignKey(x => x.SourceCategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(x => x.Context)
            .WithMany(x => x.Categories)
            .HasForeignKey(x => new { x.GuildId, x.ContextId })
            .HasPrincipalKey(x => new { x.GuildId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}