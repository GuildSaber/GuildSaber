using System.Data.Common;
using System.Linq.Expressions;
using AwesomeAssertions;
using GuildSaber.Api.Features.Players;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace GuildSaber.Common.UnitTests.Features.Players;

public class PlayerLinkedAccountIndexTests
{
    private sealed class LookupReads : DbCommandInterceptor
    {
        public int Count { get; private set; }
        public Action? OnRead { get; set; }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            OnRead?.Invoke();

            return new ValueTask<DbDataReader>(result);
        }
    }

    [Test]
    public async Task PlatformLookup_ShouldCacheHitsAndMissesAcrossScopesAndIgnoreLateFills()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        using var lookup = new PlatformPlayerLookup();
        var known = SteamId.TryCreate(76561198126131670).Value;
        var unknown = SteamId.TryCreate(76561198126131671).Value;
        var reads = new LookupReads();

        await database.Context.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.SteamId, known));

        await using var first = database.CreateContext(reads);
        await using var second = database.CreateContext(reads);

        (await lookup.FindByPlatformAsync(first, known, default)).Should().Be(new PlayerId(1));
        (await lookup.FindByPlatformAsync(first, unknown, default)).Should().BeNull();
        (await lookup.FindByPlatformAsync(second, known, default)).Should().Be(new PlayerId(1));
        (await lookup.FindByPlatformAsync(second, unknown, default)).Should().BeNull();
        reads.Count.Should().Be(2);

        var accounts = (await database.Context.Players.SingleAsync()).LinkedAccounts;

        lookup.Invalidate(accounts, default);
        reads.OnRead = () => lookup.Invalidate(accounts, default);
        (await lookup.FindByPlatformAsync(first, known, default)).Should().Be(new PlayerId(1));
        reads.OnRead = null;

        await database.Context.Players.ExecuteUpdateAsync(setters
            => setters.SetProperty(x => x.LinkedAccounts.SteamId, (SteamId?)null));

        (await lookup.FindByPlatformAsync(second, known, default)).Should().BeNull();
        (await lookup.FindByPlatformAsync(second, unknown, default)).Should().BeNull();
        reads.Count.Should().Be(4);
    }

    [Test]
    public async Task MigratedDatabase_ShouldRequireAnExplicitCubeCommunitySubject()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var error = await Assert.ThrowsAsync<PostgresException>(async () =>
            await database.Context.Database.ExecuteSqlRawAsync("""UPDATE "Players" SET "CubeCommunityId" = DEFAULT"""));

        (error?.SqlState).Should().Be(PostgresErrorCodes.NotNullViolation);
        (error?.ColumnName).Should().Be(nameof(Player.CubeCommunityId));
    }

    [Test]
    public async Task MigratedDatabase_ShouldRejectDuplicateIdentitiesPerProvider()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();

        await database.AddPlayerAsync(2);
        var steam = SteamId.TryCreate(76561198126131670).Value;

        await RejectDuplicateAsync(x => x.CubeCommunityId, CubeCommunityId.TryParse("test-subject").Value);
        await RejectDuplicateAsync(x => x.LinkedAccounts.SteamId, steam);
        await RejectDuplicateAsync(x => x.LinkedAccounts.MetaPCId, MetaPCId.TryCreate(1122334455667788).Value);
        await RejectDuplicateAsync(x => x.LinkedAccounts.BeatLeaderNativeId, BeatLeaderNativeId.TryCreate(711).Value);
        await RejectDuplicateAsync(x => x.LinkedAccounts.ScoreSaberNativeId,
            ScoreSaberNativeId.TryCreate(9151344419390780414).Value);
        await RejectDuplicateAsync(x => x.LinkedAccounts.DiscordId, DiscordId.TryCreate(42).Value);
        await RejectDuplicateAsync(x => x.LinkedAccounts.ScoreSaberId, ScoreSaberId.TryCreate(steam).Value);
        await RejectDuplicateAsync(x => x.LinkedAccounts.BeatLeaderId, steam);

        async Task RejectDuplicateAsync<T>(Expression<Func<Player, T>> property, T id)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(async () =>
                await database.Context.Players.ExecuteUpdateAsync(s => s.SetProperty(property, id)));

            (error?.SqlState).Should()
                .BeOneOf(PostgresErrorCodes.UniqueViolation, PostgresErrorCodes.ExclusionViolation);
            (error?.IsGameAccountConflict).Should().Be(id is not (CubeCommunityId or DiscordId));
        }
    }

    [Test]
    public async Task PlatformAccounts_ShouldAllowInterleavedSteamIdsAndIndependentDiscordIds()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var first = SteamId.TryCreate(76561198126131670).Value;
        var middle = SteamId.TryCreate(76561198126131671).Value;
        var last = SteamId.TryCreate(76561198126131672).Value;
        var discord = DiscordId.TryCreate(first).Value;

        await db.Players.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.LinkedAccounts.SteamId, first)
            .SetProperty(x => x.LinkedAccounts.BeatLeaderId, (BeatLeaderId)last));
        await database.AddPlayerAsync(2);
        await db.Players
            .Where(x => x.Id == new PlayerId(2))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.LinkedAccounts.ScoreSaberId, (ScoreSaberId)middle)
                .SetProperty(x => x.LinkedAccounts.DiscordId, discord));

        (await db.FindByPlatformAsync(first, default)).Should().Be(new PlayerId(1));
        (await db.FindByPlatformAsync(middle, default)).Should().Be(new PlayerId(2));
        (await db.FindByPlatformAsync(last, default)).Should().Be(new PlayerId(1));
        (await db.Players.FindByDiscordAsync(discord, default)).Should().Be(new PlayerId(2));
    }

    [Test]
    public async Task PlatformAccounts_ShouldRejectCrossProviderClaimsByAnotherPlayer()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var steam = SteamId.TryCreate(76561198126131670).Value;
        var meta = MetaPCId.TryCreate(1122334455667788).Value;
        var quest = BeatLeaderNativeId.TryCreate(711).Value;

        await db.Players.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.LinkedAccounts.BeatLeaderNativeId, quest)
            .SetProperty(x => x.LinkedAccounts.BeatLeaderId, (BeatLeaderId)steam)
            .SetProperty(x => x.LinkedAccounts.ScoreSaberId, (ScoreSaberId)meta));
        await database.AddPlayerAsync(2);
        var other = db.Players.Where(x => x.Id == new PlayerId(2));

        await RejectClaimAsync(x => x.LinkedAccounts.SteamId, steam);
        await RejectClaimAsync(x => x.LinkedAccounts.MetaPCId, meta);
        await RejectClaimAsync(x => x.LinkedAccounts.ScoreSaberId, (ScoreSaberId)steam);
        await RejectClaimAsync(x => x.LinkedAccounts.BeatLeaderId, (BeatLeaderId)meta);
        await RejectClaimAsync(x => x.LinkedAccounts.BeatLeaderId, (BeatLeaderId)quest);

        async Task RejectClaimAsync<T>(Expression<Func<Player, T>> property, T id)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(async () =>
                await other.ExecuteUpdateAsync(s => s.SetProperty(property, id)));

            (error?.SqlState).Should().Be(PostgresErrorCodes.ExclusionViolation);
            (error?.IsGameAccountConflict).Should().BeTrue();
        }
    }

    [Test]
    public async Task PlatformAccounts_ShouldKeepOneOwnerUntilTheLastLinkOrThePlayerIsRemoved()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var steam = SteamId.TryCreate(76561198126131670).Value;

        await db.Players.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.LinkedAccounts.SteamId, steam)
            .SetProperty(x => x.LinkedAccounts.BeatLeaderId, (BeatLeaderId)steam));
        (await db.FindByPlatformAsync(steam, default)).Should().Be(new PlayerId(1));

        await db.Players.ExecuteUpdateAsync(s =>
            s.SetProperty(x => x.LinkedAccounts.SteamId, (SteamId?)null));
        (await db.FindByPlatformAsync(steam, default)).Should().Be(new PlayerId(1));
        await db.Players.ExecuteUpdateAsync(s =>
            s.SetProperty(x => x.LinkedAccounts.BeatLeaderId, (BeatLeaderId?)null));
        (await db.FindByPlatformAsync(steam, default)).Should().BeNull();

        await database.AddPlayerAsync(2);
        var other = db.Players.Where(x => x.Id == new PlayerId(2));

        await other.ExecuteUpdateAsync(s => s.SetProperty(x => x.LinkedAccounts.ScoreSaberId, (ScoreSaberId)steam));
        (await db.FindByPlatformAsync(steam, default)).Should().Be(new PlayerId(2));
        await other.ExecuteDeleteAsync();
        (await db.FindByPlatformAsync(steam, default)).Should().BeNull();
    }

    [Test]
    public async Task PlatformIds_ShouldRejectValuesInTheWrongColumn()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context.Database;
        var steam = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.ExecuteSqlRawAsync("""UPDATE "Players" SET "LinkedAccounts_SteamId" = 711"""));
        var meta = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.ExecuteSqlRawAsync("""UPDATE "Players" SET "LinkedAccounts_MetaPCId" = 76561198126131670"""));
        var quest = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.ExecuteSqlRawAsync(
                """UPDATE "Players" SET "LinkedAccounts_BeatLeaderNativeId" = 1122334455667788"""));
        var beatLeader = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.ExecuteSqlRawAsync(
                """UPDATE "Players" SET "LinkedAccounts_BeatLeaderId" = 9151344419390780414"""));
        var scoreSaber = await Assert.ThrowsAsync<PostgresException>(async () =>
            await db.ExecuteSqlRawAsync(
                """UPDATE "Players" SET "LinkedAccounts_ScoreSaberNativeId" = 76561198126131670"""));

        (steam?.ConstraintName).Should().Be("CK_Players_SteamId_Range");
        (meta?.ConstraintName).Should().Be("CK_Players_MetaPCId_Range");
        (quest?.ConstraintName).Should().Be("CK_Players_BeatLeaderNativeId_Range");
        (beatLeader?.ConstraintName).Should().Be("CK_Players_BeatLeaderId_Range");
        (scoreSaber?.ConstraintName).Should().Be("CK_Players_ScoreSaberNativeId_Range");
    }

    [Test]
    public async Task NativeScoreSaberLink_ShouldRequireTheSameIdForPlatformLookup()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;
        var id = ScoreSaberId.TryCreate(9151344419390780414).Value;
        var other = ScoreSaberNativeId.TryCreate(9151344419390780415).Value;

        foreach (var native in new ScoreSaberNativeId?[] { null, other })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(async () =>
                await db.Players.ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.LinkedAccounts.ScoreSaberId, id)
                    .SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native)));

            (error?.ConstraintName).Should().Be("CK_Players_ScoreSaberNativeId_Match");
        }
    }

    [Test]
    public async Task ScoreSaberId_ShouldOnlyAcceptSupportedPlatforms()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var db = database.Context;

        foreach (var value in new[] { 711UL, SteamId.MaxValue + 1, ScoreSaberNativeId.MaxValue + 1 })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(async () =>
                await db.Database.ExecuteSqlAsync(
                    $"""UPDATE "Players" SET "LinkedAccounts_ScoreSaberId" = {(decimal)value}"""));

            (error?.ConstraintName).Should().Be("CK_Players_ScoreSaberId_Range");
        }

        var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MaxValue).Value;

        await db.Players.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native)
            .SetProperty(x => x.LinkedAccounts.ScoreSaberId, (ScoreSaberId)native));
        (await db.Players
                .Select(x => x.LinkedAccounts.ScoreSaberId)
                .SingleAsync())
            .Should().Be((ScoreSaberId)native);
    }

    [Test]
    [Arguments(nameof(PlayerLinkedAccounts.BeatLeaderId))]
    [Arguments(nameof(PlayerLinkedAccounts.SteamId))]
    [Arguments(nameof(PlayerLinkedAccounts.MetaPCId))]
    [Arguments(nameof(PlayerLinkedAccounts.BeatLeaderNativeId))]
    [Arguments(nameof(PlayerLinkedAccounts.ScoreSaberNativeId))]
    [Arguments(nameof(PlayerLinkedAccounts.ScoreSaberId))]
    [Arguments(nameof(PlayerLinkedAccounts.DiscordId))]
    public void LinkedAccount_ShouldHaveNullableUniqueIndex(string propertyName)
    {
        using var db = new ServerDbContext(new DbContextOptionsBuilder<ServerDbContext>()
            .UseNpgsql("Host=localhost;Port=1;Database=model-test;Username=test;Password=test").Options);
        var player = db.Model.FindEntityType(typeof(Player))!;
        var property = player.FindComplexProperty(nameof(Player.LinkedAccounts))!.ComplexType
            .FindProperty(propertyName)!;

        property.IsNullable.Should().BeTrue();
        var index = player.GetIndexes().Single(x => x.Properties.SequenceEqual([property]));

        index.IsUnique.Should().BeTrue();

        db.Database.GenerateCreateScript().Should().Contain(
            $"CREATE UNIQUE INDEX \"IX_Players_LinkedAccounts_{propertyName}\" ON \"Players\" (\"LinkedAccounts_{propertyName}\")");
    }
}