using GuildSaber.Database.Models.Server.Guilds;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Players;

public sealed class PlayerNotification
{
    private PlayerNotification(PlayerId playerId, GuildId guildId, DateTimeOffset createdAt, NotificationKind kind,
                               string? reason)
    {
        PlayerId = playerId;
        GuildId = guildId;
        CreatedAt = createdAt;
        Kind = kind;
        Reason = reason;
    }

    public NotificationId Id { get; init; }
    public PlayerId PlayerId { get; init; }
    public GuildId GuildId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public NotificationKind Kind { get; init; }
    public string? Reason { get; init; }
    public bool Read { get; set; }

    public Guild Guild { get; init; } = null!;

    public static PlayerNotification GuildApplicationAccepted(PlayerId playerId, GuildId guildId, DateTimeOffset now)
        => new(playerId, guildId, now, NotificationKind.GuildApplicationAccepted, null);

    public static PlayerNotification GuildApplicationRefused(
        PlayerId playerId, GuildId guildId, DateTimeOffset now, string? reason = null)
        => new(playerId, guildId, now, NotificationKind.GuildApplicationRefused, reason);

    public static PlayerNotification GuildMemberKicked(
        PlayerId playerId, GuildId guildId, DateTimeOffset now, string? reason)
        => new(playerId, guildId, now, NotificationKind.GuildMemberKicked, reason);

    public static PlayerNotification GuildMemberBanned(
        PlayerId playerId, GuildId guildId, DateTimeOffset now, string? reason)
        => new(playerId, guildId, now, NotificationKind.GuildMemberBanned, reason);

    public static PlayerNotification GuildMemberUnbanned(PlayerId playerId, GuildId guildId, DateTimeOffset now)
        => new(playerId, guildId, now, NotificationKind.GuildMemberUnbanned, null);
}

public sealed class PlayerNotificationConfiguration : IEntityTypeConfiguration<PlayerNotification>
{
    public void Configure(EntityTypeBuilder<PlayerNotification> builder)
    {
        builder.Property(x => x.Id)
            .HasConversion(from => from.Value, to => new NotificationId(to))
            .ValueGeneratedOnAdd();
        builder.Property(x => x.Reason).HasMaxLength(1000);
        builder.HasIndex(x => new { x.PlayerId, x.Id });
        builder.HasIndex(x => new { x.PlayerId, x.GuildId, x.Id });

        builder.HasOne<Player>().WithMany().HasForeignKey(x => x.PlayerId);
        builder.HasOne(x => x.Guild).WithMany().HasForeignKey(x => x.GuildId);
    }
}