extern alias Client;
using System.Text.Json;
using AwesomeAssertions;
using Client::GuildSaber.Api.Features.Guilds.Achievements.Http;
using Client::GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;
using GuildSaber.Common.StrongTypes;
using static Client::GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Common.UnitTests.Features.Achievements;

public class XpLevelProgressTests
{
    [Test]
    [Arguments(150f, 200f, 100f, 0.5f)]
    [Arguments(50f, 200f, 100f, 0f)]
    [Arguments(150f, 200f, 200f, 0.75f)]
    [Arguments(150f, 200f, 300f, 0.75f)]
    public void CardRange_ShouldUseThePreviousLowerThreshold(float current, float target, float previous,
                                                             float fraction)
    {
        var range = CheckpointXpRange.Create(
            new RequirementProgress.XpThreshold(Xp.TryCreate(current).Value, Xp.TryCreate(target).Value, null),
            Xp.TryCreate(previous).Value);

        range!.Fraction.Should().Be(fraction);
    }

    [Test]
    [Arguments(0f, 0f)]
    [Arguments(100f, 100f)]
    [Arguments(120f, 100f)]
    public void CardRange_ShouldBeAbsentForAnAlreadyMetThreshold(float current, float target)
        => CheckpointXpRange.Create(
                new RequirementProgress.XpThreshold(Xp.TryCreate(current).Value, Xp.TryCreate(target).Value, null),
                null)
            .Should().BeNull();

    [Test]
    public void CategorySummary_ShouldRequireADistinctLineForEachCategory()
    {
        var current = new CheckpointProgress.Visible(
            new CheckpointAchievement(new AchievementId(1), new AchievementRequests.AchievementInfo("Lvl 3", -1)), true,
            new RequirementProgress.Milestone(), []);
        ProfileItemProgress[] items =
            [new ProfileItemProgress.Line(new LineProgress(new AchievementLineId(1), "Tech", current, null))];

        items.GetCategorySummary(["Tech", "tech"]).Should().BeNull();
    }

    [Test]
    public void XpProgress_ShouldRoundTripThroughTheClientContract()
    {
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        CheckpointProgress checkpoint = new CheckpointProgress.Visible(
            new CheckpointAchievement(new AchievementId(3), new AchievementRequests.AchievementInfo("Level 3", -1)),
            false,
            new RequirementProgress.XpThreshold(
                Xp.TryCreate(150).Value, Xp.TryCreate(200).Value, new CategoryId(2)), []);
        var progress =
            new MemberAchievementProgress(
                new LineProgress(new AchievementLineId(1), "Main", new CheckpointProgress.Hidden(), checkpoint),
                [], default);

        var json = JsonSerializer.Serialize(progress, jsonOptions);

        json.Should().Contain("\"current\":{\"type\":\"Hidden\"}").And.Contain("\"type\":\"XpThreshold\"")
            .And.Contain("\"info\":{\"name\":\"Level 3\",\"color\":-1}");
        JsonSerializer.Deserialize<MemberAchievementProgress>(json, jsonOptions).Should().BeEquivalentTo(progress);
    }
}