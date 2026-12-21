using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GuildSaber.Common.UnitTests.Utils;

internal static class BeatLeaderProfileResponse
{
    public static HttpResponseMessage Create(string id, object? links = null, int firstScoreTime = 0, int rank = 50)
    {
        var profile = Profile(id, links, rank);

        profile["scoreStats"] = new JsonObject
        {
            ["id"] = 1, ["totalScore"] = 0, ["totalUnrankedScore"] = 0, ["totalRankedScore"] = 0,
            ["firstScoreTime"] = firstScoreTime, ["firstUnrankedScoreTime"] = 0, ["firstRankedScoreTime"] = 0,
            ["lastScoreTime"] = 0, ["lastUnrankedScoreTime"] = 0, ["lastRankedScoreTime"] = 0,
            ["averageRankedAccuracy"] = 0, ["averageWeightedRankedAccuracy"] = 0, ["averageUnrankedAccuracy"] = 0,
            ["averageAccuracy"] = 0, ["medianRankedAccuracy"] = 0, ["medianAccuracy"] = 0,
            ["topRankedAccuracy"] = 0, ["topUnrankedAccuracy"] = 0, ["topAccuracy"] = 0, ["topPp"] = 0,
            ["rankedPlayCount"] = 0, ["unrankedPlayCount"] = 0, ["totalPlayCount"] = 0,
            ["averageRankedRank"] = 0, ["averageWeightedRankedRank"] = 0, ["averageUnrankedRank"] = 0,
            ["averageRank"] = 0, ["topPlatform"] = "Steam", ["topHMD"] = 256
        };

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(profile) };
    }

    public static HttpResponseMessage WithoutStats(string id, object? links, bool omitStats)
    {
        var profile = Profile(id, links, rank: 50);

        if (!omitStats) profile["scoreStats"] = null;

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(profile) };
    }

    private static JsonObject Profile(string id, object? links, int rank) => new()
    {
        ["id"] = id, ["name"] = "Community member", ["platform"] = "Steam", ["avatar"] = "", ["country"] = "FR",
        ["bot"] = false, ["pp"] = 100, ["rank"] = rank, ["countryRank"] = 1, ["banned"] = false, ["inactive"] = false,
        ["banDescription"] = null, ["externalProfileUrl"] = "", ["linkedIds"] = JsonSerializer.SerializeToNode(links)
    };
}