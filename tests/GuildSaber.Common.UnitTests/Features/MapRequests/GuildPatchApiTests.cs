using System.Net;
using System.Text;
using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Models.Server.Guilds;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    private static Task<HttpResponseMessage> PatchGuildAsync(
        HttpClient http, string operations, CancellationToken token = default)
        => http.PatchAsync($"guilds/{_guild}",
            new StringContent(operations, Encoding.UTF8, "application/json-patch+json"), token);

    [Test]
    public async Task PatchGuild_ShouldKeepTheCreationDateAcrossEditsAndDiscordChanges()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var guilds = client.Guilds;
            const string edit = """[{"op":"replace","path":"/info/name","value":"Edited Guild"}]""";

            AsPlayer(http, _applicant);
            (await PatchGuildAsync(http, edit)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            AsPlayer(http, new PlayerId(1));
            using var updated = await PatchGuildAsync(http, edit);

            updated.StatusCode.Should().Be(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync());
            var linked = (await guilds.SetDiscordGuildIdAsync(_guild, 123)).Value;

            linked.Info.Name.Should().Be("Edited Guild");
            linked.Info.CreatedAt.Should().Be(_createdAt);
            linked.DiscordInfo.MainDiscordGuildId.Should().Be(DiscordGuildId.TryCreate(123).Value);
            (await guilds.SetDiscordGuildIdAsync(_guild, null)).Value.DiscordInfo.MainDiscordGuildId.Should().BeNull();
            (await guilds.GetByIdAsync(_guild)).Value!.Info.Should().Be(linked.Info);
        });
    }

    [Test]
    public async Task PatchGuild_ShouldRejectInvalidChangesWithoutSavingAnyOperations()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var original = (await client.Guilds.GetByIdAsync(_guild)).Value;
            string[] invalid =
            [
                """{"op":"remove","path":"/info"}""",
                """{"op":"remove","path":"/requirements"}""",
                """{"op":"remove","path":"/discordInfo"}""",
                """{"op":"replace","path":"/info/createdAt","value":"2024-01-01T00:00:00Z"}""",
                """{"op":"replace","path":"/status","value":"Featured"}""",
                """{"op":"replace","path":"/id","value":2}""",
                """{"op":"replace","path":"/info/smallName","value":"a\u0000b"}""",
                """{"op":"replace","path":"/discordInfo/inviteCode","value":"a\u0000b"}""",
                """{"op":"replace","path":"/requirements/minRank","value":-1}"""
            ];

            AsPlayer(http, new PlayerId(1));
            foreach (var operation in invalid)
            {
                using var response = await PatchGuildAsync(http,
                    $$"""[{"op":"replace","path":"/info/name","value":"Do not save"},{{operation}}]""");

                response.StatusCode.Should().Be(HttpStatusCode.BadRequest, operation);
            }

            (await client.Guilds.GetByIdAsync(_guild)).Value.Should().Be(original);
        });
    }

    [Test]
    public async Task PatchGuild_ShouldReserveDiscordReassignmentAndStatusChangesForManagers()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var db = database.Context;
            var http = client.HttpClient;
            var guilds = client.Guilds;
            var leader = new PlayerId(1);

            AsPlayer(http, _applicant);
            using var created = await PostGuildAsync(http, "Other Guild", "OTHER");

            created.StatusCode.Should().Be(HttpStatusCode.Created);
            var other = await db.Guilds.Where(x => x.Id != _guild).Select(x => x.Id).SingleAsync();

            (await guilds.SetDiscordGuildIdAsync(other, 123)).IsSuccess.Should().BeTrue();
            AsPlayer(http, leader);
            (await guilds.SetDiscordGuildIdAsync(_guild, 123)).IsFailure.Should().BeTrue();
            (await guilds.GetByDiscordIdAsync(DiscordGuildId.TryCreate(123).Value)).Value!.Id.Should().Be(other);

            await db.Players.Where(x => x.Id == leader).ExecuteUpdateAsync(setters =>
                setters.SetProperty(x => x.IsManager, true));
            using var invalid = await PatchGuildAsync(http,
                """[{"op":"replace","path":"/status","value":255}]""");

            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var changed = await PatchGuildAsync(http,
                """[{"op":"replace","path":"/status","value":"Featured"}]""");

            changed.StatusCode.Should().Be(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync());
            (await guilds.SetDiscordGuildIdAsync(_guild, 123)).IsSuccess.Should().BeTrue();
            (await guilds.GetByIdAsync(other)).Value!.DiscordInfo.MainDiscordGuildId.Should().BeNull();
            (await db.Guilds.SingleAsync(x => x.Id == _guild)).Status.Should().Be(Guild.EGuildStatus.Featured);
            var missing = await guilds.SetDiscordGuildIdAsync(new GuildId(999), 123);

            missing.Error.Should().Contain("not found");
        });
    }

    [Test]
    public async Task PatchGuild_ShouldRollBackDiscordTransferWhenAdmissionChangesBeforeSave()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var db = database.Context;
            var http = client.HttpClient;
            var discordId = DiscordGuildId.TryCreate(123).Value;

            AsPlayer(http, _applicant);
            using var created = await PostGuildAsync(http, "Other Guild", "OTHER");

            created.StatusCode.Should().Be(HttpStatusCode.Created);
            var other = await db.Guilds.Where(x => x.Id != _guild).Select(x => x.Id).SingleAsync();

            (await client.Guilds.SetDiscordGuildIdAsync(other, discordId)).IsSuccess.Should().BeTrue();
            AsPlayer(http, new PlayerId(1));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var token = timeout.Token;
            await using var transaction = await db.Database.BeginTransactionAsync(token);

            await db.Guilds.Where(x => x.Id == _guild)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Requirements.MinPP, 100), token);
            var transfer = PatchGuildAsync(http,
                """[{"op":"replace","path":"/discordInfo/mainDiscordGuildId","value":"123"}]""", token);

            await PostgresTestServer.WaitForBlockedCommandAsync(db, transfer, token);
            await transaction.CommitAsync(token);
            using var response = await transfer;

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var guild = (await client.Guilds.GetByIdAsync(_guild, token)).Value!;

            guild.Requirements.MinPP.Should().Be(100);
            guild.DiscordInfo.MainDiscordGuildId.Should().BeNull();
            (await client.Guilds.GetByDiscordIdAsync(discordId, token)).Value!.Id.Should().Be(other);
        }, manager: true);
    }
}