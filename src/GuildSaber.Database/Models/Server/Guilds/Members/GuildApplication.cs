using GuildSaber.Database.Models.Server.Players;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Members;

public sealed class GuildApplication
{
    public required GuildApplicationId Id { get; init; }
    public required GuildId GuildId { get; init; }
    public required PlayerId PlayerId { get; init; }
    public required DateTimeOffset SubmittedAt { get; init; }
    public string? Introduction { get; init; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public PlayerId? ReviewedById { get; set; }
    public bool? Accepted { get; set; }
    public string? RefusalReason { get; set; }

    public Member Member { get; init; } = null!;
}

public sealed class GuildApplicationConfiguration : IEntityTypeConfiguration<GuildApplication>
{
    public void Configure(EntityTypeBuilder<GuildApplication> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasConversion(id => id.Value, id => new GuildApplicationId(id))
            .ValueGeneratedNever();
        builder.Property(x => x.Introduction).HasMaxLength(1000);
        builder.Property(x => x.RefusalReason).HasMaxLength(1000);
        builder.HasOne(x => x.Member).WithMany().HasForeignKey(x => new { x.GuildId, x.PlayerId });
        builder.HasOne<Player>().WithMany().HasForeignKey(x => x.ReviewedById).OnDelete(DeleteBehavior.SetNull);

        const string pending = $"\"{nameof(GuildApplication.ReviewedAt)}\" IS NULL";
        builder.HasIndex(x => new { x.GuildId, x.PlayerId }).IsUnique().HasFilter(pending);
        builder.HasIndex(x => new { x.GuildId, x.SubmittedAt, x.Id }).HasFilter(pending);
    }
}