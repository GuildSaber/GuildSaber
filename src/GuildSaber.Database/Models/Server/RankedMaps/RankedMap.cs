using GuildSaber.Database.Extensions;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using GuildSaber.Database.Models.Server.RankedScores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.RankedMaps;

public class RankedMap
{
    public RankedMapId Id { get; init; }

    public GuildId GuildId { get; init; }
    public ContextId ContextId { get; init; }
    public MapRequestThreadId ThreadId { get; init; }

    public required RankedMapInfo Info { get; set; }
    public required RankedMapRequirements Requirements { get; set; }
    public required RankedMapRating Rating { get; init; }

    public Context Context { get; init; } = null!;
    public MapRequestThread Thread { get; init; } = null!;
    public IList<MapVersion> MapVersions { get; init; } = null!;
    public IList<Category> Categories { get; init; } = null!;
    public IList<RankedMapListAchievement> Achievements { get; init; } = null!;
    public IList<RankedScore> RankedScores { get; init; } = null!;
}

public class RankedMapConfiguration : IEntityTypeConfiguration<RankedMap>
{
    public const string CategoryJoinTableName = "RankedMapCategories";

    private sealed class RankedMapCategory
    {
        public ContextId ContextId { get; init; }
        public RankedMapId RankedMapId { get; init; }
        public CategoryId CategoryId { get; init; }
    }

    public void Configure(EntityTypeBuilder<RankedMap> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(x => x.Value, x => new RankedMapId(x))
            .ValueGeneratedOnAdd();
        builder.HasIndex(x => x.ContextId);

        builder.ComplexProperty(x => x.Info);
        builder.ComplexProperty(x => x.Requirements).Configure(new RankedMapRequirementsConfiguration());
        builder.ComplexProperty(x => x.Rating).Configure(new RankedMapRatingConfiguration());

        builder.HasOne<Guild>()
            .WithMany(x => x.RankedMaps).HasForeignKey(x => x.GuildId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Context)
            .WithMany(x => x.RankedMaps).HasForeignKey(x => x.ContextId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Thread)
            .WithOne(x => x.RankedMap)
            .HasForeignKey<RankedMap>(x => x.ThreadId)
            .IsRequired()
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasMany(x => x.Categories)
            .WithMany()
            .UsingEntity<RankedMapCategory>(
                CategoryJoinTableName,
                join => join.HasOne<Category>().WithMany()
                    .HasForeignKey(x => new { x.ContextId, x.CategoryId })
                    .HasPrincipalKey(x => new { x.ContextId, x.Id }),
                join => join.HasOne<RankedMap>().WithMany()
                    .HasForeignKey(x => new { x.ContextId, x.RankedMapId })
                    .HasPrincipalKey(x => new { x.ContextId, x.Id }),
                join => join.HasKey(x => new { x.ContextId, x.RankedMapId, x.CategoryId }));
        builder.HasMany(x => x.MapVersions).WithOne()
            .HasForeignKey(x => x.RankedMapId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.RankedScores).WithOne()
            .HasForeignKey(x => x.RankedMapId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}