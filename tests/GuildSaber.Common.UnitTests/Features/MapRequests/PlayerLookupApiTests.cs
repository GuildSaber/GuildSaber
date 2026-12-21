using System.Net;
using AwesomeAssertions;
using GuildSaber.Common.Services.BeatLeader.Models.StrongTypes;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using GuildSaber.Common.StrongTypes;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    [Test]
    public async Task PublicPlayerResponses_ShouldExposeLinkedAccountsAndKeepTheCubeCommunitySubjectPrivate()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var players = database.Context.Players.Where(x => x.Id == _applicant);
            var subject = await players
                .Select(x => x.CubeCommunityId)
                .SingleAsync();
            var verified = BeatLeaderId.TryCreate(711).Value;
            var steam = SteamId.TryCreate(76561198126131670).Value;

            await players.ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.LinkedAccounts.BeatLeaderId, verified)
                .SetProperty(x => x.LinkedAccounts.SteamId, steam));

            foreach (var route in new[] { "players", $"players/{_applicant}", $"players/{_applicant}/extended" })
            {
                var response = await client.HttpClient.GetStringAsync(route);

                response.Should().Contain($"\"{verified}\"");
                response.Should().Contain($"\"{steam}\"");
                response.Should().NotContain(subject.ToString());
                response.Should().NotContainEquivalentOf("cubeCommunity");
            }
        });
    }

    [Test]
    public async Task PlatformLookup_ShouldResolveEachLinkedAccountWithoutSigningIn()
    {
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var steam = SteamId.TryCreate(76561198126131670).Value;
            var meta = MetaPCId.TryCreate(1122334455667788).Value;
            var quest = BeatLeaderNativeId.TryCreate(711).Value;
            var native = ScoreSaberNativeId.TryCreate(ScoreSaberNativeId.MaxValue).Value;
            var beatLeader = BeatLeaderId.TryCreate(76561198126131671).Value;
            var scoreSaber = ScoreSaberId.TryCreate(1122334455667789).Value;

            await database.Context.Players
                .Where(x => x.Id == _applicant)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.LinkedAccounts.SteamId, steam)
                    .SetProperty(x => x.LinkedAccounts.MetaPCId, meta)
                    .SetProperty(x => x.LinkedAccounts.BeatLeaderNativeId, quest)
                    .SetProperty(x => x.LinkedAccounts.ScoreSaberNativeId, native)
                    .SetProperty(x => x.LinkedAccounts.BeatLeaderId, beatLeader)
                    .SetProperty(x => x.LinkedAccounts.ScoreSaberId, scoreSaber));

            PlatformAccountId[] accounts =
                [steam, meta, quest, native, beatLeader.PlatformAccountId, scoreSaber.PlatformAccountId];

            foreach (var account in accounts)
                (await client.Players.LookupPlayerIdByPlatformAccountIdAsync(account)).Value.Should().Be(_applicant);

            var unlinked = BeatLeaderNativeId.TryCreate(712).Value;

            (await client.Players.LookupPlayerIdByPlatformAccountIdAsync(unlinked)).Value.Should().BeNull();
            using var invalid = await client.HttpClient.GetAsync("players/lookup/platform/0");

            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var retired = await client.HttpClient.GetAsync($"players/lookup/beatleader/{steam}");

            retired.StatusCode.Should().Be(HttpStatusCode.NotFound);
        });
    }
}