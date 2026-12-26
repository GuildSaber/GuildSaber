using System.Data.Common;
using AwesomeAssertions;
using GuildSaber.Api.Features.Auth.Authorization;
using GuildSaber.Api.Features.Guilds.Contexts;
using GuildSaber.Api.Features.Guilds.Points;
using GuildSaber.Api.Features.Guilds.Points.Http;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.PointCurves.Http;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Boosts;
using LinqKit;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Context = GuildSaber.Database.Models.Server.Guilds.Context;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    public enum GuildCommitFault { None, BeforeCommit, AfterCommit }

    private sealed class GuildCommitFailure(GuildCommitFault fault) : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            FailOnce(GuildCommitFault.BeforeCommit);
            return ValueTask.FromResult(result);
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            FailOnce(GuildCommitFault.AfterCommit);
            return Task.CompletedTask;
        }

        private void FailOnce(GuildCommitFault stage)
        {
            if (fault != stage) return;

            fault = GuildCommitFault.None;
            throw new TimeoutException($"Simulated timeout while committing a guild write ({stage}).");
        }
    }

    private static ServerDbContext CreateGuildWriteContext(TestDatabase database, GuildCommitFault fault)
    {
        var options = new DbContextOptionsBuilder<ServerDbContext>()
            .UseNpgsql(database.Context.Database.GetConnectionString(), npgsql =>
                npgsql.EnableRetryOnFailure(2, TimeSpan.Zero, null))
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);

        options.WithExpressionExpanding().AddInterceptors(new GuildCommitFailure(fault));

        return new ServerDbContext(options.Options);
    }

    [Test]
    [Arguments(false, GuildCommitFault.BeforeCommit)]
    [Arguments(false, GuildCommitFault.AfterCommit)]
    [Arguments(true, GuildCommitFault.BeforeCommit)]
    [Arguments(true, GuildCommitFault.AfterCommit)]
    public async Task GuildContextWrite_ShouldReturnCommittedResultAndClearCaches(bool delete, GuildCommitFault fault)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var db = CreateGuildWriteContext(database, fault);
        var builder = WebApplication.CreateBuilder();

        builder.Services.AddHybridCache();
        builder.Services.AddScoped(_ => database.CreateContext());
        await using var app = builder.Build();
        var cache = app.Services.GetRequiredService<HybridCache>();
        var scopes = app.Services.GetRequiredService<IServiceScopeFactory>();
        var settings = Options.Create(new GuildContextSettings { RequiredBoostPoints = 3 });
        var service = new GuildContextService(db, settings, cache, app.Lifetime);
        var contexts = database.Context.Contexts;

        if (delete)
        {
            await contexts.Where(x => x.Id == _target)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Type, Context.EContextType.Custom));
            (await GuildPermissionHandler.GetGuildIdFromContextAsync(_target, scopes, cache))
                .Should().Be(_guild.ToString());

            var result = await service.DeleteAsync(_guild, _target, "Other", CancellationToken.None);

            (await contexts.SingleAsync()).Id.Should().Be(_source);
            result.IsSuccess.Should().BeTrue();
            (await GuildPermissionHandler.GetGuildIdFromContextAsync(_target, scopes, cache)).Should().BeNull();
        }
        else
        {
            await contexts.Where(x => x.Id == _target).ExecuteDeleteAsync();
            database.Context.Boosts.Add(new Boost
            {
                GuildId = _guild, PlayerId = new PlayerId(1), AddedAt = _createdAt, Type = Boost.EBoostType.Tier3
            });
            await database.Context.SaveChangesAsync();

            var result = await service.CreateAsync(_guild, new ContextInfo("Season", ""), CancellationToken.None);
            var created = await contexts.SingleAsync(x => x.Type == Context.EContextType.Custom);

            result.IsSuccess.Should().BeTrue();
            result.Value.Id.Should().Be(created.Id);
        }
    }

    [Test]
    [Arguments(false, GuildCommitFault.None)]
    [Arguments(false, GuildCommitFault.BeforeCommit)]
    [Arguments(false, GuildCommitFault.AfterCommit)]
    [Arguments(true, GuildCommitFault.None)]
    [Arguments(true, GuildCommitFault.BeforeCommit)]
    [Arguments(true, GuildCommitFault.AfterCommit)]
    public async Task GuildPointWrite_ShouldQueueOneBackfillAfterCommit(bool attach, GuildCommitFault fault)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var db = CreateGuildWriteContext(database, fault);
        await using var services =
            new ServiceCollection().AddLogging().AddHybridCache().Services.BuildServiceProvider();
        var queue = new PointRefreshQueue(database);
        var curves = new PointCurveService(db, TimeProvider.System, queue, new UnusedScopeFactory(),
            services.GetRequiredService<HybridCache>());
        var service = new PointService(db, curves);

        if (attach)
        {
            await AddAccuracyCurveAsync(database.Context);
            var id = await database.Context.Points.Select(x => x.Id).SingleAsync();

            (await service.AttachAsync(_guild, id, _source, CancellationToken.None)).Should().BeTrue();
        }
        else
        {
            var request = new PointRequests.CreatePoint(new PointResponses.PointInfo("AP", "Accuracy points"),
                new PointCurveRequests.UpdateSettings(
                    [new PointCurveRequests.Sample(32, 100), new PointCurveRequests.Sample(0, 100)], [], 0,
                    new PointCurveRequests.Policy.Shared()), [_source]);

            var result = await service.CreateAsync(_guild, request, CancellationToken.None);

            result.IsSuccess.Should().BeTrue();
            (await database.Context.Points.SingleAsync()).Id.Should().Be(result.Value.Id);
        }

        var attached = await database.Context.Contexts
            .Where(x => x.Id == _source)
            .SelectMany(x => x.Points)
            .CountAsync();

        attached.Should().Be(1);
        queue.Jobs.Should().ContainSingle();
    }
}