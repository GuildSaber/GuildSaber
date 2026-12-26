using AwesomeAssertions;
using GuildSaber.Api.Features.RankedScores.Pipelines;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.RankedMaps;
using Microsoft.EntityFrameworkCore;
using Context = GuildSaber.Database.Models.Server.Guilds.Context;

namespace GuildSaber.Common.UnitTests.Features.PointCurves;

public class ContextScoreLockTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ContextRemovalAndMapWrite_ShouldWaitForEachOther(bool removalFirst)
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        using var timeout = new CancellationTokenSource(_timeout);
        var token = timeout.Token;
        var holder = database.Context;
        var map = await holder.RankedMaps
            .Select(x => new { x.Id, x.ContextId })
            .SingleAsync(token);
        await using var waiter = database.CreateContext();
        await using var holdingTransaction = await holder.Database.BeginTransactionAsync(token);
        await using var waitingTransaction = await waiter.Database.BeginTransactionAsync(token);

        await AcquireAsync(holder, removalFirst, token);
        var waiting = AcquireAsync(waiter, !removalFirst, token);

        try
        {
            await PostgresTestServer.WaitForBlockedCommandAsync(holder, waiting, token);
            waiting.IsCompleted.Should().BeFalse();
        }
        finally
        {
            await holdingTransaction.CommitAsync(token);
            await waiting;
        }

        Task AcquireAsync(ServerDbContext db, bool removal, CancellationToken cancellationToken)
            => removal
                ? RankedScoreUpdateRankPipeline.LockContextMapsAsync(map.ContextId, db, cancellationToken)
                : RankedScoreUpdateRankPipeline.LockMapsAsync([map.Id], db, cancellationToken);
    }

    [Test]
    public async Task ContextRemoval_ShouldUseOneLockAndAllowWritersOnOtherContexts()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        using var timeout = new CancellationTokenSource(_timeout);
        var token = timeout.Token;
        var db = database.Context;
        var map = await db.RankedMaps.SingleAsync(token);
        var other = new Context
        {
            GuildId = map.GuildId, Type = Context.EContextType.Custom, Info = new ContextInfo("Other", "")
        };

        db.Contexts.Add(other);
        await db.SaveChangesAsync(token);

        var second = CopyMap(new RankedMapId(2), map.ContextId);
        var unrelated = CopyMap(new RankedMapId(3), other.Id);

        db.RankedMaps.AddRange(second, unrelated);
        await db.SaveChangesAsync(token);

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await using var writer = database.CreateContext();
        await using var writeTransaction = await writer.Database.BeginTransactionAsync(token);

        await RankedScoreUpdateRankPipeline.LockContextMapsAsync(map.ContextId, db, token);
        await RankedScoreUpdateRankPipeline.LockMapsAsync([unrelated.Id], writer, token);

        const string heldLocks = """
                                 SELECT count(*)::int AS "Value" FROM pg_locks
                                 WHERE pid = pg_backend_pid() AND locktype = 'advisory'
                                 """;

        (await db.Database.SqlQueryRaw<int>(heldLocks).SingleAsync(token)).Should().Be(1);

        RankedMap CopyMap(RankedMapId id, ContextId contextId) => new()
        {
            Id = id,
            GuildId = map.GuildId,
            ContextId = contextId,
            Thread = new MapRequestThread
            {
                Id = new MapRequestThreadId(id.Value), ContextId = contextId, CreatedAt = DateTimeOffset.UtcNow
            },
            Info = map.Info,
            Requirements = map.Requirements,
            Rating = map.Rating
        };
    }
}