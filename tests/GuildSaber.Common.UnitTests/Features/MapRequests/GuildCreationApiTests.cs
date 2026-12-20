using System.Net;
using AwesomeAssertions;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private static Task<HttpResponseMessage> PostGuildAsync(
        HttpClient http, string name, string smallName, CancellationToken token = default)
        => http.PostAsJsonAsync("guilds", new
        {
            info = new { name, smallName, description = "Test guild creation", color = -1, createdAt = _createdAt },
            requirements = new { requireSubmission = false }
        }, token);

    [Test]
    public async Task CreateGuild_ShouldAllowOnlyOneConcurrentRequestForTheFoundersLastSlot()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var db = database.Context;

            AsPlayer(http, _applicant);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var token = timeout.Token;

            await using var transaction = await db.Database.BeginTransactionAsync(token);

            await db.Database.ExecuteSqlAsync(
                $"""SELECT 1 FROM "Players" WHERE "Id" = {_applicant.Value} FOR UPDATE""", token);
            var first = PostGuildAsync(http, "First Guild", "FIRST", token);
            var second = PostGuildAsync(http, "Second Guild", "SECOND", token);
            const string waiting = """
                                   SELECT count(DISTINCT blocked.pid) >= 2 AS "Value"
                                   FROM pg_locks blocked JOIN pg_locks player_lock USING (pid)
                                   WHERE NOT blocked.granted AND player_lock.relation = '"Players"'::regclass
                                       AND player_lock.database = (
                                           SELECT oid FROM pg_database WHERE datname = current_database()
                                       )
                                   """;

            while (!await db.Database.SqlQueryRaw<bool>(waiting).SingleAsync(token))
                await Task.Delay(25, token);
            await transaction.CommitAsync(token);

            using var firstResponse = await first;
            using var secondResponse = await second;
            var responses = new[] { firstResponse, secondResponse };

            responses.Select(x => x.StatusCode).Should()
                .BeEquivalentTo([HttpStatusCode.Created, HttpStatusCode.Unauthorized]);
            var rejected = responses.Single(x => x.StatusCode == HttpStatusCode.Unauthorized);

            (await rejected.Content.ReadAsStringAsync(token)).Should().Contain("Too many guilds");
            var founder = await db.Members.SingleAsync(x => x.PlayerId == _applicant, token);

            founder.Permissions.Should().Be(Member.EPermission.GuildLeader);
            founder.JoinState.Should().Be(Member.EJoinState.Joined);
            (await db.Guilds.CountAsync(x => x.Id != _guild, token)).Should().Be(1);
            (await db.Contexts.CountAsync(x => x.GuildId == founder.GuildId, token)).Should().Be(1);
            (await db.ContextMembers.CountAsync(x => x.PlayerId == _applicant, token)).Should().Be(1);
        });
    }

    [Test]
    public async Task CreateGuild_ShouldJoinTheFounderAsLeaderInTheDefaultContext()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var db = database.Context;

            AsPlayer(http, _applicant);
            using var created = await PostGuildAsync(http, "New Guild", "NEW");

            created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());

            var founder = await db.Members.SingleAsync(x => x.PlayerId == _applicant);

            founder.JoinState.Should().Be(Member.EJoinState.Joined);
            founder.Permissions.Should().Be(Member.EPermission.GuildLeader);
            var context = await db.Contexts.SingleAsync(x => x.GuildId == founder.GuildId);

            founder.GuildId.Value.Should().BeGreaterThan(2);
            context.Id.Value.Should().BeGreaterThan(2);
            var membership = await db.ContextMembers.SingleAsync(x => x.PlayerId == _applicant);

            membership.GuildId.Should().Be(founder.GuildId);
            membership.ContextId.Should().Be(context.Id);

            var applications = $"guilds/{founder.GuildId}/applications";

            (await http.GetAsync(applications)).StatusCode.Should().Be(HttpStatusCode.OK);
            await db.Members
                .Where(x => x.PlayerId == _applicant)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.JoinState, Member.EJoinState.None));
            (await http.GetAsync(applications)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        });
    }
}