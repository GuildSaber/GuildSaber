using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Auth;

/// <summary>Records a completed Cube Community sign-in or refresh to reject replayed and outdated callbacks.</summary>
public sealed record ConsumedCubeCommunityTicket(
    UuidV7 Id,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt,
    CubeCommunityId Subject,
    DiscordId? DiscordId);

public class ConsumedCubeCommunityTicketConfiguration : IEntityTypeConfiguration<ConsumedCubeCommunityTicket>
{
    public void Configure(EntityTypeBuilder<ConsumedCubeCommunityTicket> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion<Guid>(from => from, to => UuidV7.CreateUnsafe(to)!.Value)
            .ValueGeneratedNever();

        builder.Property(x => x.Subject)
            .HasConversion(from => from.ToString(), to => CubeCommunityId.CreateUnsafe(to))
            .HasMaxLength(CubeCommunityId.MaxLength);
        builder.Property(x => x.DiscordId)
            .HasConversion<ulong?>(from => from, to => DiscordId.CreateUnsafe(to));

        builder.HasIndex(x => x.ExpiresAt);
        builder.HasIndex(x => new { x.Subject, x.IssuedAt });
        builder.HasIndex(x => new { x.DiscordId, x.IssuedAt });
    }
}