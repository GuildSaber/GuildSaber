using GuildSaber.Database.Extensions;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.Hardware;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Votes;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Players;

public class Player
{
    public PlayerId Id { get; init; }

    public required CubeCommunityId CubeCommunityId { get; init; }

    public required PlayerInfo Info { get; set; }
    public required PlayerLinkedAccounts LinkedAccounts { get; set; }
    public required PlayerSubscriptionInfo SubscriptionInfo { get; set; }
    public required EPlatform Platform { get; set; }
    public HmdId? HmdId { get; set; }
    public bool IsManager { get; set; }

    public Hmd? Hmd { get; set; }
    public IList<Member> Members { get; init; } = null!;
    public IList<MapRequestThread> RequestThreads { get; init; } = null!;
    public IList<MapProposal> Proposals { get; init; } = null!;
    public IList<MapRequestThreadBoost> RequestThreadBoosts { get; init; } = null!;
    public IList<MapProposalVote> ProposalVotes { get; init; } = null!;

    public enum EPlatform
    {
        Unknown = 0,
        Steam = 1,
        MetaNative = 2,
        MetaPC = 3
    }
}

public class PlayerConfiguration : IEntityTypeConfiguration<Player>
{
    public void Configure(EntityTypeBuilder<Player> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .HasConversion(from => from.Value, to => new PlayerId(to))
            .ValueGeneratedOnAdd();

        builder.Property(x => x.CubeCommunityId)
            .HasConversion(from => from.ToString(), to => CubeCommunityId.CreateUnsafe(to))
            .HasMaxLength(CubeCommunityId.MaxLength);
        builder.HasIndex(x => x.CubeCommunityId).IsUnique();

        builder.ComplexProperty(x => x.Info);
        builder.ComplexProperty(x => x.LinkedAccounts).Configure(new PlayerLinkedAccountsConfiguration());
        builder.ComplexProperty(x => x.SubscriptionInfo);

        builder.HasIndex(x => x.LinkedAccounts.BeatLeaderId).IsUnique();
        builder.HasIndex(x => x.LinkedAccounts.SteamId).IsUnique();
        builder.HasIndex(x => x.LinkedAccounts.MetaPCId).IsUnique();
        builder.HasIndex(x => x.LinkedAccounts.BeatLeaderNativeId).IsUnique();
        builder.HasIndex(x => x.LinkedAccounts.ScoreSaberNativeId)
            .IsUnique().HasFilter("\"LinkedAccounts_ScoreSaberNativeId\" IS NOT NULL");
        builder.HasIndex(x => x.LinkedAccounts.ScoreSaberId).IsUnique();
        builder.HasIndex(x => x.LinkedAccounts.DiscordId).IsUnique();

        // Platform lookups and ownership constraints use the same disjoint ID ranges.
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_Players_SteamId_Range",
                FormattableString.Invariant(
                    $"\"LinkedAccounts_SteamId\" BETWEEN {SteamId.MinValue} AND {SteamId.MaxValue}"));
            table.HasCheckConstraint("CK_Players_MetaPCId_Range",
                FormattableString.Invariant(
                    $"\"LinkedAccounts_MetaPCId\" BETWEEN {MetaPCId.MinValue} AND {MetaPCId.MaxValue}"));
            table.HasCheckConstraint("CK_Players_BeatLeaderNativeId_Range",
                FormattableString.Invariant(
                    $"\"LinkedAccounts_BeatLeaderNativeId\" BETWEEN {BeatLeaderNativeId.MinValue} AND {BeatLeaderNativeId.MaxValue}"));
            table.HasCheckConstraint("CK_Players_ScoreSaberNativeId_Range",
                FormattableString.Invariant(
                    $"\"LinkedAccounts_ScoreSaberNativeId\" BETWEEN {ScoreSaberNativeId.MinValue} AND {ScoreSaberNativeId.MaxValue}"));
            table.HasCheckConstraint("CK_Players_BeatLeaderId_Range",
                FormattableString.Invariant($"""
                                             "LinkedAccounts_BeatLeaderId"
                                                 BETWEEN {BeatLeaderNativeId.MinValue} AND {BeatLeaderNativeId.MaxValue}
                                             OR "LinkedAccounts_BeatLeaderId"
                                                 BETWEEN {MetaPCId.MinValue} AND {SteamId.MaxValue}
                                             """));
            table.HasCheckConstraint("CK_Players_ScoreSaberId_Range",
                FormattableString.Invariant($"""
                                             "LinkedAccounts_ScoreSaberId"
                                                 BETWEEN {MetaPCId.MinValue} AND {SteamId.MaxValue}
                                             OR "LinkedAccounts_ScoreSaberId"
                                                 BETWEEN {ScoreSaberNativeId.MinValue} AND {ScoreSaberNativeId.MaxValue}
                                             """));
            table.HasCheckConstraint("CK_Players_ScoreSaberNativeId_Match",
                FormattableString.Invariant($"""
                                             "LinkedAccounts_ScoreSaberId"
                                                 NOT BETWEEN {ScoreSaberNativeId.MinValue} AND {ScoreSaberNativeId.MaxValue}
                                             OR "LinkedAccounts_ScoreSaberNativeId" IS NOT DISTINCT FROM "LinkedAccounts_ScoreSaberId"
                                             """));
        });

        builder.HasOne(x => x.Hmd)
            .WithMany().HasForeignKey(x => x.HmdId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Members)
            .WithOne(x => x.Player)
            .HasForeignKey(x => x.PlayerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.RequestThreads)
            .WithOne(x => x.Author)
            .HasForeignKey(x => x.AuthorId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(x => x.Proposals)
            .WithOne(x => x.Author)
            .HasForeignKey(x => x.AuthorId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}