extern alias Client;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;
using Color = System.Drawing.Color;
using Context = GuildSaber.Database.Models.Server.Guilds.Context;
using GuildRequests = Client::GuildSaber.Api.Features.Guilds.Http.GuildRequests;
using GuildResponses = Client::GuildSaber.Api.Features.Guilds.Http.GuildResponses;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    [Test]
    public async Task UpdateContext_ShouldOnlyReplaceLocalInfoIncludingOnASyncTarget()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            AsPlayer(client.HttpClient, new PlayerId(1));
            (await client.Guilds.SetContextSyncAsync(_guild, _pair)).IsSuccess.Should().BeTrue();

            var request = new GuildRequests.UpdateContext("  Season  ", "  Winter rankings  ");

            (await client.Guilds.UpdateContextAsync(_guild, _target, request)).IsSuccess.Should().BeTrue();

            var target = (await client.Guilds.GetContextAsync(_guild, _target)).Value!.Value;
            var guild = (await client.Guilds.GetExtendedByIdAsync(_guild)).Value!;
            var source = guild.Contexts.Single(x => x.Id == _source);

            target.Info.Should().Be(new GuildResponses.GuildContextInfo("Season", "Winter rankings"));
            target.CategoryIds.Should().Equal(guild.Categories.Where(x => x.ContextId == _target).Select(x => x.Id));
            target.CategoryIds.Should().ContainSingle().Which.Should().NotBe(source.CategoryIds.Single());
            guild.Contexts.Single(x => x.Id == _target).Should().BeEquivalentTo(target);
            source.Info.Name.Should().Be("Main");
            (await client.Guilds.GetContextSyncAsync(_guild)).Value.Should().NotBeNull();

            (await client.Guilds.UpdateContextAsync(_guild, _target, new GuildRequests.UpdateContext("Summer")))
                .IsSuccess.Should().BeTrue();
            (await client.Guilds.GetContextAsync(_guild, _target)).Value!.Value.Info.Description.Should().BeEmpty();
        });
    }

    [Test]
    public async Task UpdateContext_ShouldValidateTheSameFieldsAsCreation()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var invalid = new GuildRequests.UpdateContext[]
            {
                new(" "), new("A\0B"), new(new string('a', 65)), new("Valid", "A\0B"),
                new("Valid", new string('b', 129))
            };

            AsPlayer(http, new PlayerId(1));
            foreach (var request in invalid)
                (await http.PutAsJsonAsync("guilds/1/contexts/1", request)).StatusCode.Should()
                    .Be(HttpStatusCode.BadRequest);

            (await client.Guilds.GetContextAsync(_guild, _source)).Value!.Value.Info.Name.Should().Be("Main");
            (await client.Guilds.UpdateContextAsync(_guild, _source, new GuildRequests.UpdateContext("New name")))
                .IsSuccess.Should().BeTrue();
            (await client.Guilds.GetContextAsync(_guild, _source)).Value!.Value.Info.Name.Should().Be("New name");
        });
    }

    private static ContextId AddForeignContextAndRankingTeamMember(TestDatabase database)
    {
        var otherGuild = new GuildId(2);
        var context = new ContextId(3);

        database.Context.AddRange(
            new Guild
            {
                Id = otherGuild,
                Info = GuildInfo.TryCreate("Other Guild", "OTHER", "Another guild", Color.White, _createdAt).Value,
                Requirements = default, Status = Guild.EGuildStatus.Unverified, DiscordInfo = default
            },
            new Context
            {
                Id = context, GuildId = otherGuild, Type = Context.EContextType.Custom,
                Info = new ContextInfo("Foreign", "")
            },
            CreateJoinedMember(_applicant, Member.EPermission.RankingTeam));

        return context;
    }

    [Test]
    public async Task ContextWrites_ShouldRequireLeadershipAndScopeTheResourceToTheGuild()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;
        var foreign = AddForeignContextAndRankingTeamMember(database);

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;

            await CheckAsync("guilds/1/contexts/2", "Other", HttpStatusCode.Unauthorized);
            AsPlayer(http, _applicant);
            await CheckAsync("guilds/1/contexts/2", "Other", HttpStatusCode.Forbidden);
            AsPlayer(http, new PlayerId(1));
            await CheckAsync($"guilds/1/contexts/{foreign}", "Foreign", HttpStatusCode.NotFound);
            (await db.Contexts.SingleAsync(x => x.Id == foreign)).Info.Name.Should().Be("Foreign");

            async Task CheckAsync(string route, string name, HttpStatusCode expected)
            {
                (await http.GetAsync($"{route}/deletion-preview")).StatusCode.Should().Be(expected);
                (await http.PutAsJsonAsync(route, new GuildRequests.UpdateContext("Rename"))).StatusCode.Should()
                    .Be(expected);
                (await http.DeleteAsync($"{route}?confirmName={name}")).StatusCode.Should().Be(expected);
            }
        });
    }

    [Test]
    public async Task UploadCategoryLogo_ShouldAllowTheGuildLeaderAndRejectNonMembers()
    {
        await using var database = await TestDatabase.CreateAsync();
        using var storage = new RecordingStorage();
        await RunApiAsync(database, async (client, _) =>
        {
            static MemoryStream Logo() => new(Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));

            var category = (await client.Categories.GetAllByContextIdAsync(_source)).Value.Single().Id;

            AsPlayer(client.HttpClient, _applicant);
            (await client.Categories.UploadLogoAsync(_source, category, Logo())).IsFailure.Should().BeTrue();
            storage.Uploads.Should().BeEmpty();

            AsPlayer(client.HttpClient, new PlayerId(1));
            (await client.Categories.UploadLogoAsync(_source, category, Logo())).IsSuccess.Should().BeTrue();
            storage.Uploads.Should().Equal($"categories/{category}/logo.png");
        }, storage: storage);
    }

    [Test]
    public async Task DeleteContext_ShouldCheckTheCommittedNameAfterAConcurrentRename()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        await RunApiAsync(database, async (client, _) =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var token = timeout.Token;
            AsPlayer(client.HttpClient, new PlayerId(1));
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            await db.Contexts.Where(x => x.Id == _target).ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Type, Context.EContextType.Custom)
                .SetProperty(x => x.Info.Name, "Renamed"), token);
            var deletion = client.HttpClient.DeleteAsync("guilds/1/contexts/2?confirmName=Other", token);

            await PostgresTestServer.WaitForBlockedCommandAsync(db, deletion, token);
            await transaction.CommitAsync(token);
            using var response = await deletion;

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await response.Content.ReadFromJsonAsync<GuildResponses.ContextDeletionConflict>(token))!
                .Code.Should().Be("context_name_mismatch");
            (await db.Contexts.SingleAsync(x => x.Id == _target, token)).Info.Name.Should().Be("Renamed");
        });
    }

    [Test]
    public async Task DeleteContext_ShouldProtectDefaultAndSyncedContextsAndRequireTheCurrentName()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        await db.Contexts.Where(x => x.Id == _target)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Type, Context.EContextType.Custom));
        await RunApiAsync(database, async (client, _) =>
        {
            const string route = "guilds/1/contexts/2";
            var http = client.HttpClient;

            AsPlayer(http, new PlayerId(1));
            (await http.DeleteAsync(route)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await http.DeleteAsync($"{route}?confirmName=")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.Guilds.GetContextDeletionPreviewAsync(_guild, _source)).Value.IsDefault.Should().BeTrue();
            await ExpectConflictAsync("guilds/1/contexts/1?confirmName=Main", "default_context");

            (await client.Guilds.SetContextSyncAsync(_guild, _pair)).IsSuccess.Should().BeTrue();
            (await client.Guilds.GetContextDeletionPreviewAsync(_guild, _target)).Value.SyncActive.Should().BeTrue();
            await ExpectConflictAsync($"{route}?confirmName=Other", "context_sync_active",
                new GuildResponses.ContextSync(_source, _target));
            (await client.Guilds.DisableContextSyncAsync(_guild, _source, _target)).IsSuccess.Should().BeTrue();

            const string name = "Summer + Fall & Winter";
            (await client.Guilds.UpdateContextAsync(_guild, _target, new GuildRequests.UpdateContext(name)))
                .IsSuccess.Should().BeTrue();
            await ExpectConflictAsync($"{route}?confirmName=Other", "context_name_mismatch");
            var mismatch = await client.Guilds.DeleteContextAsync(_guild, _target, name.ToLowerInvariant());

            mismatch.Error.Conflict!.Code.Should().Be("context_name_mismatch");
            (await client.Guilds.DeleteContextAsync(_guild, _target, name)).IsSuccess.Should().BeTrue();
            (await client.Guilds.GetContextAsync(_guild, _target)).Value.Should().BeNull();
            (await http.DeleteAsync($"{route}?confirmName=Other")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.Guilds.GetContextLimitAsync(_guild)).Value.Current.Should().Be(1);

            async Task ExpectConflictAsync(string path, string code, GuildResponses.ContextSync? sync = null)
            {
                using var response = await http.DeleteAsync(path);

                response.StatusCode.Should().Be(HttpStatusCode.Conflict);
                response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
                var conflict = (await response.Content.ReadFromJsonAsync<GuildResponses.ContextDeletionConflict>())!;

                conflict.Code.Should().Be(code);
                conflict.Sync.Should().Be(sync);
            }
        });
    }

    [Test]
    public async Task DeleteContext_ShouldPreviewAndRemoveOnlyItsOwnRankingAndProgress()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        await db.Contexts.Where(x => x.Id == _source)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Type, Context.EContextType.Custom));

        await RunApiAsync(database, async (client, _) =>
        {
            var playerId = new PlayerId(1);

            await AddAccuracyCurveAsync(db);
            db.ContextMembers.AddRange(
                new ContextMember { ContextId = _source, GuildId = _guild, PlayerId = playerId },
                new ContextMember { ContextId = _target, GuildId = _guild, PlayerId = playerId });
            await db.SaveChangesAsync();

            AsPlayer(client.HttpClient, new PlayerId(1));
            await AcceptSourceAsync(client, new MapProposalId(1));

            var preview = (await client.Guilds.GetContextDeletionPreviewAsync(_guild, _source)).Value;

            preview.Should().Be(new GuildResponses.ContextDeletionPreview(
                _source, _guild, "Main", false, false, 1, 1, 1, 1, 1, 0));
            (await client.Guilds.DeleteContextAsync(_guild, _source, "Main")).IsSuccess.Should().BeTrue();
            (await db.Contexts.SingleAsync()).Id.Should().Be(_target);
            (await db.ContextMembers.SingleAsync()).ContextId.Should().Be(_target);
            (await db.Members.SingleAsync()).PlayerId.Should().Be(playerId);
            (await db.Points.CountAsync()).Should().Be(1);
            (await db.Achievements.AnyAsync()).Should().BeFalse();
            (await db.Categories.AnyAsync()).Should().BeFalse();
            (await db.MapRequestThreads.AnyAsync()).Should().BeFalse();
            (await db.MapProposals.AnyAsync()).Should().BeFalse();
            (await db.RankedMaps.AnyAsync()).Should().BeFalse();
        });
    }
}