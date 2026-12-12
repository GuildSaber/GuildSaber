using GuildSaber.Database.Models.Server.Players;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Members;

public sealed class GuildModerationEntry
{
    public EntryId Id { get; init; }
    public required GuildId GuildId { get; init; }
    public required PlayerId PlayerId { get; init; }
    public required PlayerId ModeratorId { get; init; }
    public required EAction Action { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public string? Reason { get; init; }

    public Player Player { get; init; } = null!;
    public Player Moderator { get; init; } = null!;
    public readonly record struct EntryId(long Value);

    public enum EAction : byte
    {
        Kick = 1,
        Ban = 2,
        BanApplicant = 3,
        Unban = 4
    }
}

public sealed class GuildModerationEntryConfiguration : IEntityTypeConfiguration<GuildModerationEntry>
{
    public void Configure(EntityTypeBuilder<GuildModerationEntry> builder)
    {
        builder.Property(x => x.Id).HasConversion(id => id.Value, id => new GuildModerationEntry.EntryId(id))
            .ValueGeneratedOnAdd();
        builder.Property(x => x.Reason).HasMaxLength(1000);
        builder.HasIndex(x => new { x.GuildId, x.CreatedAt, x.Id });

        builder.HasOne<Guild>().WithMany().HasForeignKey(x => x.GuildId);
        builder.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId);
        builder.HasOne(x => x.Moderator).WithMany().HasForeignKey(x => x.ModeratorId);
    }
}