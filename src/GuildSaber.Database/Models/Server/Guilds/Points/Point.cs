using GuildSaber.Database.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Points;

public class Point
{
    public PointId Id { get; init; }
    public GuildId GuildId { get; init; }
    public uint Version { get; init; }

    public PointInfo Info { get; set; }
    public ModifierValues ModifierValues { get; set; }
    public required CurveSettings CurveSettings { get; set; }
    public WeightingSettings WeightingSettings { get; set; }
}

public class PointConfiguration : IEntityTypeConfiguration<Point>
{
    public void Configure(EntityTypeBuilder<Point> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(from => from.Value, to => new PointId(to))
            .UseIdentityByDefaultColumn()
            .HasIdentityOptions(startValue: 4);
        // Use PostgreSQL's row version to recognize settings written by another scoring worker.
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate();
        builder.HasOne<Guild>().WithMany(x => x.Points).HasForeignKey(x => x.GuildId);
        builder.ComplexProperty(x => x.Info).Configure(new PointInfoConfiguration());
        builder.ComplexProperty(x => x.ModifierValues);
        builder.ComplexProperty(x => x.CurveSettings).Configure(new CurveSettingsConfiguration());
        builder.ComplexProperty(x => x.WeightingSettings);
    }
}