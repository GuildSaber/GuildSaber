using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;

namespace GuildSaber.Common.UnitTests.Features.Achievements;

public class AchievementProgressionTests
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    [Test]
    public void DiffStarRequirement_ShouldRoundTripWithItsSelectedCategoryFilter()
    {
        Requirement requirement = new Requirement.DiffStar(DifficultyStar.CreateUnsafe(19), 3,
            MaxStar: DifficultyStar.CreateUnsafe(21),
            CategoryFilter: new CategoryFilter.AllSelected([new CategoryId(1), new CategoryId(2)]));

        var json = JsonSerializer.Serialize(requirement, _jsonOptions);
        var deserialized = JsonSerializer.Deserialize<Requirement>(json, _jsonOptions);

        json.Should().Contain("\"type\":\"DiffStar\"").And.Contain("\"type\":\"AllSelected\"")
            .And.Contain("\"minStar\":19").And.Contain("\"maxStar\":21");
        var rule = deserialized.Should().BeOfType<Requirement.DiffStar>().Which;
        rule.MinStar.Should().Be(DifficultyStar.CreateUnsafe(19));
        rule.MaxStar.Should().Be(DifficultyStar.CreateUnsafe(21));
        rule.CategoryFilter
            .Should().BeOfType<CategoryFilter.AllSelected>().Which.CategoryIds.Should()
            .Equal(new CategoryId(1), new CategoryId(2));
    }

    [Test]
    public void MilestoneRequirement_ShouldRoundTripThroughJson()
    {
        Requirement requirement = new Requirement.Milestone();

        var json = JsonSerializer.Serialize(requirement, _jsonOptions);
        var deserialized = JsonSerializer.Deserialize<Requirement>(json, _jsonOptions);

        json.Should().Be("""{"type":"Milestone"}""");
        deserialized.Should().Be(requirement);
    }
}