extern alias Client;
using System.Net;
using AwesomeAssertions;
using Client::GuildSaber.Api.Shared;
using Client::GuildSaber.CSharpClient.Routes.RankedMaps;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Members;
using AchievementEdit = Client::GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses.AchievementEdit;
using AchievementRequests = Client::GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;
using RankedMapRequests = Client::GuildSaber.Api.Features.RankedMaps.Http.RankedMapRequests;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    [Test]
    public async Task RankedMapExclusion_ShouldDefaultToFalseAndRoundTripWithoutRefreshingProgress()
    {
        await using var database = await TestDatabase.CreateAsync();
        await RunApiAsync(database, async (client, queue) =>
        {
            var http = client.HttpClient;
            http.DefaultRequestHeaders.Add("X-Test-Player", "1");
            using var response = await http.PostAsJsonAsync($"contexts/{_source}/achievements", new
            {
                info = new { name = "One pass", color = 0 },
                requirement = new { type = "DiffStar", minStar = 1, requiredPassCount = 1 }
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created);
            var created = (await response.Content.ReadFromJsonAsync<AchievementEdit>())!;
            created.ExcludeFromRankedMaps.Should().BeFalse();
            var refreshes = queue.Count;

            var achievements = client.Achievements;
            var excluded = (await achievements.UpdateAsync(_source, created.Id,
                created.ToSaveRequest() with { ExcludeFromRankedMaps = true })).Value!;
            excluded.ExcludeFromRankedMaps.Should().BeTrue();
            var loaded = (await achievements.GetForEditAsync(_source, created.Id)).Value!;
            loaded.Should().BeEquivalentTo(excluded);
            loaded.ToSaveRequest().ExcludeFromRankedMaps.Should().BeTrue();
            var restored = (await achievements.UpdateAsync(_source, created.Id, created.ToSaveRequest())).Value!;
            restored.Should().BeEquivalentTo(created);
            (await achievements.GetForEditAsync(_source, created.Id)).Value.Should().BeEquivalentTo(created);
            queue.Count.Should().Be(refreshes);
        });
    }

    [Test]
    public async Task RankedMapExclusion_ShouldOnlyRemoveSummariesAndRespectHiddenAchievements()
    {
        await using var database = await TestDatabase.CreateAsync();
        await RunApiAsync(database, async (client, _) =>
        {
            var player = new PlayerId(1);
            var headers = client.HttpClient.DefaultRequestHeaders;
            headers.Add("X-Test-Player", player.ToString());
            await AcceptSourceAsync(client, new MapProposalId(1));
            var maps = client.RankedMaps;
            var page = new PaginatedRequestOptions<RankedMapRequests.ERankedMapSorter>();
            var mapId = (await maps.GetAsync(_source, default, page)).Value.Data.Single().Id;
            var listed = (await maps.GetByIdAsync(mapId)).Value!.Achievements.Single().Id;
            var achievements = client.Achievements;
            var reward = Xp.TryCreate(10).Value;
            var category = new CategoryId(1);
            var excluded = (await achievements.CreateAsync(_source, new AchievementRequests.SaveAchievement(
                new AchievementRequests.AchievementInfo("Pass XP", 0),
                new AchievementRequests.Requirement.DiffStar(default, 1, PerPassXp: reward),
                ExcludeFromRankedMaps: true))).Value!;
            excluded.ExcludeFromRankedMaps.Should().BeTrue();
            var secretReward = Xp.TryCreate(2.5f).Value;
            var secret = (await achievements.CreateAsync(_source, new AchievementRequests.SaveAchievement(
                new AchievementRequests.AchievementInfo("Secret", 0),
                new AchievementRequests.Requirement.AccStar(default, 1, PerPassXp: secretReward),
                HideUntilEarned: true))).Value!;
            database.Context.ContextMembers.Add(new ContextMember
            {
                GuildId = _guild, ContextId = _source, PlayerId = player,
                AchievementStats = [new MemberAchievementStat { AchievementId = secret.Id, IsEarned = true }]
            });
            await database.Context.SaveChangesAsync();

            headers.Remove("X-Test-Player");
            var visible = (await achievements.GetViewAsync(excluded.Id)).Value!;
            visible.Info.Should().Be(excluded.Info);
            visible.ExcludeFromRankedMaps.Should().BeTrue();
            (await achievements.GetViewAsync(secret.Id)).Value.Should().BeNull();
            (await achievements.GetByContextIdAsync(_source)).Value!.Select(x => x.Id).Should()
                .Equal(listed, excluded.Id);
            (await maps.GetByIdAsync(mapId)).Value!.Achievements.Select(x => x.Id).Should().Equal(listed);
            var detail = (await maps.GetByIdWithScoresAsync(mapId, player)).Value!;
            var paged = (await maps.GetWithScoresAsync(_source, player, default, page)).Value.Data.Single();
            foreach (var result in new[] { detail, paged })
            {
                result.RankedMap.Achievements.Select(x => x.Id).Should().Equal(listed);
                result.EstimatedPassXp.Should().Be(reward);
                result.GetEstimatedPassXp(category).Should().Be(reward);
                result.GetEstimatedPassXp(new CategoryId(2)).Should().BeNull();
            }

            headers.Add("X-Test-Player", player.ToString());
            (await achievements.GetViewAsync(secret.Id)).Value!.HideUntilEarned.Should().BeTrue();
            var mine = (await maps.GetByIdWithScoresAtMeAsync(mapId)).Value!;
            var myPage = (await maps.GetWithScoresAtMeAsync(_source, default, page)).Value.Data.Single();
            foreach (var result in new[] { mine, myPage })
            {
                result.RankedMap.Achievements.Select(x => x.Id).Should().Equal(listed, secret.Id);
                result.GetEstimatedPassXp(null).Should().Be(Xp.TryCreate(12.5f).Value);
                result.GetEstimatedPassXp(category).Should().Be(Xp.TryCreate(12.5f).Value);
            }

            var legacy = mine with { EstimatedPassXpByCategory = null };
            legacy.GetEstimatedPassXp(category).Should().Be(secretReward);
            (mine with { EstimatedPassXpByCategory = [] }).GetEstimatedPassXp(category).Should().BeNull();

            var hidden = (await achievements.UpdateAsync(_source, secret.Id,
                secret.ToSaveRequest() with { ExcludeFromRankedMaps = true })).Value!;
            hidden.HideUntilEarned.Should().BeTrue();
            (await achievements.GetViewAsync(secret.Id)).Value!.Info.Should().Be(secret.Info);
            (await maps.GetByIdAsync(mapId)).Value!.Achievements.Select(x => x.Id).Should().Equal(listed);
        });
    }
}