using GuildSaber.Database.Extensions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Players;

public readonly record struct PlayerLinkedAccounts(
    SteamId? SteamId,
    MetaPCId? MetaPCId,
    BeatLeaderNativeId? BeatLeaderNativeId,
    ScoreSaberNativeId? ScoreSaberNativeId,
    ScoreSaberId? ScoreSaberId,
    BeatLeaderId? BeatLeaderId,
    DiscordId? DiscordId
)
{
    public EPlatformSource SteamIdSource { get; init; }
    public EPlatformSource MetaPCIdSource { get; init; }

    public enum EPlatformSource : byte { Unknown, CubeCommunity, BeatLeader, ScoreSaber }

    public PlayerLinkedAccounts ResolvePlatforms(
        SteamId? beatLeaderSteamId, MetaPCId? beatLeaderMetaPCId, BeatLeaderNativeId? beatLeaderNativeId)
    {
        var beatLeader = BeatLeaderId?.PlatformAccountId;
        var scoreSaber = ScoreSaberId?.PlatformAccountId;
        var steam = ResolvePlatform(SteamIdSource == EPlatformSource.CubeCommunity ? SteamId : null,
            beatLeader?.SteamId ?? beatLeaderSteamId, scoreSaber?.SteamId);
        var meta = ResolvePlatform(MetaPCIdSource == EPlatformSource.CubeCommunity ? MetaPCId : null,
            beatLeader?.MetaPCId ?? beatLeaderMetaPCId, scoreSaber?.MetaPCId);

        return this with
        {
            SteamId = steam.Id,
            SteamIdSource = steam.Source,
            MetaPCId = meta.Id,
            MetaPCIdSource = meta.Source,
            BeatLeaderNativeId = beatLeader?.BeatLeaderNativeId ?? beatLeaderNativeId
        };
    }

    private static (T? Id, EPlatformSource Source) ResolvePlatform<T>(
        T? direct, T? beatLeader, T? scoreSaber) where T : struct
        => (direct, beatLeader, scoreSaber) switch
        {
            (not null, _, _) => (direct, EPlatformSource.CubeCommunity),
            (_, not null, _) => (beatLeader, EPlatformSource.BeatLeader),
            (_, _, not null) => (scoreSaber, EPlatformSource.ScoreSaber),
            _ => default
        };
}

public class PlayerLinkedAccountsConfiguration : IComplexPropertyConfiguration<PlayerLinkedAccounts>
{
    public ComplexPropertyBuilder<PlayerLinkedAccounts> Configure(ComplexPropertyBuilder<PlayerLinkedAccounts> builder)
    {
        builder.Property(x => x.SteamId).HasConversion<ulong?>(from => from, to => SteamId.CreateUnsafe(to));
        builder.Property(x => x.MetaPCId).HasConversion<ulong?>(from => from, to => MetaPCId.CreateUnsafe(to));
        builder.Property(x => x.BeatLeaderNativeId).HasConversion<ulong?>(from => from,
            to => BeatLeaderNativeId.CreateUnsafe(to));
        builder.Property(x => x.ScoreSaberNativeId).HasConversion<ulong?>(from => from,
            to => to == null ? null : ScoreSaberNativeId.TryCreate(to.Value).Value);
        builder.Property(x => x.ScoreSaberId).HasConversion<ulong?>(from => from,
            to => to == null ? null : ScoreSaberId.TryCreate(to.Value).Value);
        builder.Property(x => x.BeatLeaderId).HasConversion<ulong?>(from => from,
            to => to == null ? null : BeatLeaderId.TryCreate(to.Value).Value);
        builder.Property(x => x.DiscordId).HasConversion<ulong?>(from => from, to => DiscordId.CreateUnsafe(to));

        return builder;
    }
}