using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Setup;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    public async Task MemberRefresh_ShouldRetryWhenOnlyPointTotalsChangedWhileWaitingForTheLock()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();

        await database.AddScoreAsync(1, 800);

        var db = database.Context;
        var player = new PlayerId(1);
        var context = await db.Contexts.Include(x => x.Points).SingleAsync();
        await using var provider = Services(database, new StatsQueries());
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>()
            .RecalculatePlayerScoresForMapAsync(_map, _point, player);

        // A waiting refresh must retry with a new snapshot. Exercise the API's actual retry configuration.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });

        builder.Logging.ClearProviders();
        builder.Configuration[$"ConnectionStrings:{Constants.ServerDbConnectionStringKey}"] =
            db.Database.GetConnectionString();
        builder.AddDatabase();
        builder.Services.AddGuildMembersFeature();

        await using var app = builder.Build();
        await using var waiting = app.Services.CreateAsyncScope();
        var members = waiting.ServiceProvider.GetRequiredService<MemberStatsPipeline>();
        var points = new MemberPointStatsPipeline(db, NullLogger<MemberPointStatsPipeline>.Instance);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = timeout.Token;

        // A point-only refresh creates the first overall total. No achievement or XP changes touch the member.
        await using var transaction = await db.Database.BeginTransactionAsync(token);

        await MemberStatsPipeline.LockMembersAsync(db, context.GuildId, context.Id, [player], token);
        await points.RecalculateLockedAsync([player], MemberStatsContext.From(context), true, token);

        var refresh = members.RefreshAsync(player, context, token);

        await PostgresTestServer.WaitForBlockedCommandAsync(db, refresh, token);
        await transaction.CommitAsync(token);
        await refresh;

        var total = await db.MemberPointStats.SingleAsync(token);

        total.CategoryId.Should().BeNull();
        total.PassCount.Should().Be(1);
        total.Points.Should().Be(120);
        (await db.ContextMembers.SingleAsync(token)).Xp.Should().BeNull();
    }
}