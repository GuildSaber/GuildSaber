using System.Net;
using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    [Test]
    public async Task AttachGuildPoint_ShouldRequireLeadershipAndCheckBothResourcesInTheGuild()
    {
        await using var database = await TestDatabase.CreateAsync();
        var foreign = AddForeignContextAndRankingTeamMember(database);
        var queue = new PointRefreshQueue(database);

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;

            await AddAccuracyCurveAsync(database.Context);
            var pointId = await database.Context.Points.Select(x => x.Id).SingleAsync();
            var route = $"{PointsUrl}/{pointId}/contexts";

            (await http.PutAsync($"{route}/{_target}", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            AsPlayer(http, _applicant);
            (await http.PutAsync($"{route}/{_target}", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            AsPlayer(http, new PlayerId(1));
            (await http.PutAsync($"{route}/{foreign}", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await http.PutAsync($"{route}/99", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await http.PutAsync($"{PointsUrl}/99/contexts/{_target}", null)).StatusCode.Should()
                .Be(HttpStatusCode.NotFound);
            (await database.Context.Contexts.AnyAsync(x => x.Points.Any())).Should().BeFalse();
            queue.Jobs.Should().BeEmpty();
        }, heavyQueue: queue);
    }

    [Test]
    public async Task AttachGuildPoint_ShouldLetManagersRestoreAnUnattachedPointOnlyWithinItsGuild()
    {
        await using var database = await TestDatabase.CreateAsync();
        var foreign = AddForeignContextAndRankingTeamMember(database);
        var queue = new PointRefreshQueue(database);

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;

            await AddAccuracyCurveAsync(database.Context);
            var pointId = await database.Context.Points.Select(x => x.Id).SingleAsync();

            AsPlayer(http, new PlayerId(1));
            using var wrongGuild = await http.PutAsync($"guilds/2/points/{pointId}/contexts/{foreign}", null);

            wrongGuild.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.Guilds.AttachPointAsync(_guild, pointId, _target)).IsSuccess.Should().BeTrue();
            (await client.Guilds.GetPointAsync(_guild, pointId)).Value!.ContextIds.Should().Equal(_target);
            queue.Jobs.Should().ContainSingle();
        }, manager: true, heavyQueue: queue);
    }

    [Test]
    public async Task AttachGuildPoint_ShouldBackfillOnlyTheNewContextOnceForCompetingRequests()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        var player = new PlayerId(1);
        var queue = new PointRefreshQueue(database);

        db.ContextMembers.AddRange(
            new ContextMember { GuildId = _guild, ContextId = _source, PlayerId = player },
            new ContextMember { GuildId = _guild, ContextId = _target, PlayerId = player });

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;

            AsPlayer(http, player);
            var point = (await client.Guilds.CreatePointAsync(_guild, GuildPoint(_source))).Value!;
            await AcceptSourceAsync(client, new MapProposalId(1));
            (await client.Guilds.SetContextSyncAsync(_guild, _pair)).IsSuccess.Should().BeTrue();
            // Both maps have the same eligible play. Run only the attachment job to check its scope.
            queue.Jobs.Clear();
            db.Scores.Add(new BeatLeaderScore
            {
                PlayerId = player, SongDifficultyId = new SongDifficulty.SongDifficultyId(1), BeatLeaderScoreId = null,
                BaseScore = BaseScore.CreateUnsafe(92).Value, Modifiers = default, SetAt = _createdAt,
                MaxCombo = 1, IsFullCombo = true, MissedNotes = 0, BadCuts = 0, Statistics = null
            });
            await db.SaveChangesAsync();

            var route = $"{PointsUrl}/{point.Id}/contexts/{_target}";
            var first = http.PutAsync(route, null);
            using var second = await http.PutAsync(route, null);
            using var response = await first;

            response.StatusCode.Should().Be(HttpStatusCode.NoContent);
            second.StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await client.Guilds.AttachPointAsync(_guild, point.Id, _target)).IsSuccess.Should().BeTrue();
            (await client.Guilds.GetPointAsync(_guild, point.Id)).Value!.ContextIds.Should().Equal(_source, _target);
            (await client.Guilds.GetContextAsync(_guild, _target)).Value!.Value.PointIds.Should().Equal(point.Id);
            (await db.RankedScores.AnyAsync()).Should().BeFalse();

            var job = queue.Jobs.Should().ContainSingle().Which;

            await job(CancellationToken.None);
            (await db.PointGivingRankedScores.SingleAsync()).ContextId.Should().Be(_target);
            (await db.MemberPointStats.SingleAsync(x => x.CategoryId == null)).ContextId.Should().Be(_target);
            (await db.RankedMapPointCurves.SingleAsync()).BenchmarkAccuracies.Should().Equal(0.8);
        }, heavyQueue: queue);
    }
}