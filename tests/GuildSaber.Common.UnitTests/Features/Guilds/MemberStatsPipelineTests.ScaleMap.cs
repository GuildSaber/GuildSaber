using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.RankedScores;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    private static async Task MeasureScaleMapAsync(PointCurveTestDatabase database)
    {
        var commands = new CommandCounter();
        var queue = new CurveQueue();
        await using var provider = Services(database, commands, queue: queue);
        var db = database.Context;

        foreach (var id in new[] { 2, 1 })
        {
            var mapId = new RankedMapId(id);
            var players = Enumerable.Range(1, ScaleMembers)
                .Where(player => Enumerable.Range(0, ScalePasses(player)).Any(k => ScaleMapId(player, k) == id))
                .ToArray();
            var popularity = id == 2 ? "typical" : "popular";
            var label = $"Scale {popularity} map {id} ({players.Length} members)";

            // Tied scores share a rank. The typical map has only 21 of the 25 possible score values.
            var bands = players.Select(player => player % 25).Distinct().OrderDescending().ToArray();

            players.Should().HaveCount(id == 2 ? 100 : ScaleMembers);
            await MeasureMapRevisionsAsync(db, provider, commands, queue, mapId, label, 1, async (_, minimum) =>
            {
                var map = await db.RankedMaps.SingleAsync(x => x.Id == mapId);
                var ranked = await db.RankedScores.Where(x => x.RankedMapId == mapId).ToArrayAsync();
                var points = ranked.GroupBy(x => x.PointId).ToArray();
                int? excluded = minimum.HasValue ? id : null;

                map.Requirements.MinAccuracy.Should().Be(minimum);
                points.Should().HaveCount(2);

                foreach (var point in points)
                {
                    point.Select(x => x.PlayerId.Value).Order().Should().Equal(players);

                    if (minimum.HasValue)
                        point.OfType<InvalidRankedScore>().Should().HaveCount(players.Length)
                            .And.OnlyContain(x =>
                                x.InvalidReason == InvalidRankedScore.EInvalidReason.MinAccuracyRequirements);
                    else
                        point.OfType<ValidRankedScore>().Should().HaveCount(players.Length)
                            .And.OnlyContain(x =>
                                x.IsSelected && x.Rank == Array.IndexOf(bands, x.PlayerId.Value % 25) + 1);
                }

                await VerifyScalePointsAsync(db, excludedMap: excluded);
                await VerifyScaleAchievementsAsync(db, excludedMap: excluded);
            });
        }
    }
}