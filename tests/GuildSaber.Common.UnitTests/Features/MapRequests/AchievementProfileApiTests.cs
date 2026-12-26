extern alias Client;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Utils;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Members;
using Microsoft.EntityFrameworkCore;
using AchievementRequests = Client::GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;
using LineRequests = Client::GuildSaber.Api.Features.Guilds.Achievements.Lines.Http.AchievementLineRequests;
using ProfileRequests = Client::GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http.AchievementProfileRequests;
using static Client::GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    [Test]
    public async Task MemberProfile_ShouldKeepPinOrderAndDistinguishEmptySelectionsFromDefaults()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        AddProfileMember(db);

        await RunApiAsync(database, async (client, queue) =>
        {
            var http = client.HttpClient;
            var profiles = client.Achievements;
            var achievement = new ProfileRequests.Item.Achievement(new AchievementId(1));

            AsPlayer(http, new PlayerId(1));
            var main = (await profiles.CreateLineAsync(_source,
                new LineRequests.Definition("Overall", [achievement.AchievementId]))).Value!;
            var line = new ProfileRequests.Item.Line(main.Id);
            var defaults = new ProfileRequests.Defaults([achievement], main.Id);

            (await profiles.UpdateProfileDefaultsAsync(_source, defaults)).IsSuccess.Should().BeTrue();
            AsPlayer(http, _applicant);
            var inherited = (await profiles.GetProfileAtMeAsync(_source)).Value!;

            inherited.UsesDefaults.Should().BeTrue();
            inherited.Items.Should().Equal(defaults.Items);

            var custom = new ProfileRequests.Selection([line, achievement]);

            (await profiles.UpdateProfileAtMeAsync(_source, custom)).IsSuccess.Should().BeTrue();
            var saved = (await profiles.GetProfileAtMeAsync(_source)).Value!;

            saved.UsesDefaults.Should().BeFalse();
            saved.Items.Should().Equal(custom.Items);

            var card = (await client.AchievementStats.GetAtMeAsync(_source)).Value!;

            card.ProfileItems[0].Should().BeOfType<ProfileItemProgress.Line>().Which.Progress.Id.Should().Be(main.Id);
            card.ProfileItems[1].Should().BeOfType<ProfileItemProgress.Achievement>().Which.Checkpoint.Should()
                .BeOfType<CheckpointProgress.Visible>().Which.Achievement.Id.Should().Be(achievement.AchievementId);
            (await profiles.UpdateProfileAtMeAsync(_source, new ProfileRequests.Selection([])))
                .IsSuccess.Should().BeTrue();
            var empty = (await profiles.GetProfileAtMeAsync(_source)).Value!;
            var minimal = (await client.AchievementStats.GetAtMeAsync(_source)).Value!;

            empty.UsesDefaults.Should().BeFalse();
            empty.Items.Should().BeEmpty();
            minimal.ProfileItems.Should().BeEmpty();
            minimal.MainLine!.Id.Should().Be(main.Id);

            (await profiles.ResetProfileAtMeAsync(_source)).IsSuccess.Should().BeTrue();
            (await profiles.GetProfileAtMeAsync(_source)).Value.Should().BeEquivalentTo(inherited);
            (await db.MemberAchievementProfiles.AnyAsync()).Should().BeFalse();
            queue.Count.Should().Be(0);
        });
    }

    [Test]
    public async Task MemberProfile_ShouldRejectUnavailablePinsAndRespectTheViewersEarnedAchievements()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        AddProfileMember(db);

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var profiles = client.Achievements;
            var path = $"contexts/{_source}/members/@me/achievement-profile";

            (await http.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            AsPlayer(http, new PlayerId(1));
            (await http.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await profiles.UpdateProfileAtMeAsync(_source, new ProfileRequests.Selection([])))
                .IsFailure.Should().BeTrue();
            var secret = (await profiles.CreateAsync(_source, new AchievementRequests.SaveAchievement(
                new AchievementRequests.AchievementInfo("Secret", 0),
                new AchievementRequests.Requirement.XpThreshold(default), HideUntilEarned: true))).Value!;
            var hidden = new ProfileRequests.Item.Achievement(secret.Id);
            var line = (await profiles.CreateLineAsync(_source, new LineRequests.Definition("Line", [secret.Id])))
                .Value!;
            var other = (await profiles.CreateLineAsync(_target, new LineRequests.Definition("Other", []))).Value!;
            var selected = new ProfileRequests.Item.Line(line.Id);

            AsPlayer(http, _applicant);
            (await profiles.GetLinesAsync(_source)).Value!.Lines.Should().ContainSingle().Which.Id.Should().Be(line.Id);
            (await profiles.GetByContextIdAsync(_source)).Value!.Should().NotContain(x => x.Id == secret.Id);
            (await profiles.UpdateProfileAtMeAsync(_source, new ProfileRequests.Selection([selected])))
                .IsSuccess.Should().BeTrue();

            ProfileRequests.Item[][] invalidSelections =
                [[selected, selected], [hidden], [new ProfileRequests.Item.Line(other.Id)]];

            foreach (var invalid in invalidSelections)
            {
                using var response = await http.PutAsJsonAsync(path, new ProfileRequests.Selection(invalid));

                response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                (await profiles.GetProfileAtMeAsync(_source)).Value!.Items.Should().Equal(selected);
            }

            db.MemberAchievementStats.Add(new MemberAchievementStat
            {
                GuildId = _guild, ContextId = _source, PlayerId = _applicant, AchievementId = secret.Id, IsEarned = true
            });
            await db.SaveChangesAsync();
            var custom = new ProfileRequests.Selection([hidden, selected]);

            (await profiles.UpdateProfileAtMeAsync(_source, custom)).IsSuccess.Should().BeTrue();
            (await profiles.GetProfileAtMeAsync(_source)).Value!.Items.Should().Equal(custom.Items);
            (await profiles.GetByContextIdAsync(_source)).Value!.Should().Contain(x => x.Id == secret.Id);
            http.DefaultRequestHeaders.Remove("X-Test-Player");
            var guest = (await client.AchievementStats.GetByPlayerIdAsync(_applicant, _source)).Value!;

            guest.ProfileItems.Should().ContainSingle().Which.Should().BeOfType<ProfileItemProgress.Line>()
                .Which.Progress.Current.Should().BeOfType<CheckpointProgress.Hidden>();

            await db.MemberAchievementStats.ExecuteDeleteAsync();
            AsPlayer(http, _applicant);
            (await profiles.GetProfileAtMeAsync(_source)).Value!.Items.Should().Equal(selected);
        });
    }

    [Test]
    public async Task MemberProfile_ShouldReturnNotFoundWhenMembershipEndsDuringSelection()
    {
        await using var database = await TestDatabase.CreateAsync();
        var db = database.Context;

        AddProfileMember(db);

        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            var path = $"contexts/{_source}/members/@me/achievement-profile";
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var token = timeout.Token;

            AsPlayer(http, _applicant);
            await using var transaction = await db.Database.BeginTransactionAsync(token);

            await db.ContextMembers.Where(x => x.ContextId == _source && x.PlayerId == _applicant)
                .ExecuteDeleteAsync(token);
            var save = http.PutAsJsonAsync(path, new ProfileRequests.Selection([]), token);

            await PostgresTestServer.WaitForBlockedCommandAsync(db, save, token);
            await transaction.CommitAsync(token);
            using var response = await save;

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await db.MemberAchievementProfiles.AnyAsync(token)).Should().BeFalse();
        });
    }

    private static void AddProfileMember(ServerDbContext db)
    {
        db.Members.Add(CreateJoinedMember(_applicant));
        db.ContextMembers.Add(new ContextMember { GuildId = _guild, ContextId = _source, PlayerId = _applicant });
    }
}