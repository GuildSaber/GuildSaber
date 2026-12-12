using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.Players;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    [Test]
    public async Task GuildApplicationMigration_ShouldBackfillOnlyPendingRequestsWithoutSendingNotifications()
    {
        await using var database = await TestDatabase.CreateAsync(targetMigration: "ExcludeAchievementFromRankedMaps");
        var db = database.Context;
        var applicant = new PlayerId(2);
        db.Players.Add(new Player
        {
            Id = applicant, Info = new PlayerInfo("Applicant", "", "", _createdAt),
            Platform = default, LinkedAccounts = default, SubscriptionInfo = default
        });
        db.Members.AddRange(
            new Member
            {
                GuildId = _guild, PlayerId = new PlayerId(1), CreatedAt = _createdAt, EditedAt = _transitionAt,
                Permissions = default, JoinState = Member.EJoinState.Joined, Priority = 0
            },
            new Member
            {
                GuildId = _guild, PlayerId = applicant, CreatedAt = _createdAt, EditedAt = _transitionAt,
                Permissions = default, JoinState = Member.EJoinState.Requested, Priority = 0
            });
        await db.SaveChangesAsync();

        await db.Database.MigrateAsync();

        var pending = await db.GuildApplications.SingleAsync();
        pending.Id.Value.Should().NotBeEmpty();
        pending.GuildId.Should().Be(_guild);
        pending.PlayerId.Should().Be(applicant);
        pending.SubmittedAt.Should().Be(_createdAt);
        pending.ReviewedAt.Should().BeNull();
        pending.Accepted.Should().BeNull();
        (await db.PlayerNotifications.AnyAsync()).Should().BeFalse();
    }
}