using AwesomeAssertions;
using GuildSaber.Api.Features.MapRequests.Services;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Snapshots;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    public async Task BenchmarkRankedMapEdits()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_BENCHMARK") == "1", "Opt-in performance run");

        await using var database = await PointCurveTestDatabase.CreateAsync(true);
        var commands = new CommandCounter();
        var queue = new CurveQueue();
        await using var provider = Services(database, commands, queue: queue);
        var db = database.Context;

        await PrepareMemberEditsAsync(database, provider);

        await MeasureMapRevisionsAsync(db, provider, commands, queue, _map, "Ranked map criteria", 4,
            (categoryId, minimum) => VerifyMapRevisionAsync(db, categoryId, minimum));
    }

    private static async Task MeasureMapRevisionsAsync(
        ServerDbContext db, IServiceProvider provider, CommandCounter commands, CurveQueue queue,
        RankedMapId mapId, string label, int runs, Func<CategoryId, Accuracy?, Task> verify)
    {
        var map = await db.RankedMaps
            .Include(x => x.MapVersions)
            .Include(x => x.Categories)
            .AsSplitQuery()
            .SingleAsync(x => x.Id == mapId);
        var version = map.MapVersions.Single();
        var category = map.Categories.Single();
        var reviewer = new PlayerId(1);

        for (var run = 0; run < runs; run++)
        {
            // Every play on the edited map falls below 90% in both fixtures.
            await MeasureRevisionAsync(run, Accuracy.TryCreate(90).Value);
            await MeasureRevisionAsync(run, null);
        }

        return;

        async Task MeasureRevisionAsync(int run, Accuracy? minimum)
        {
            // Time acceptance of a submitted revision and the resulting job. Keep proposal preparation outside.
            var now = DateTimeOffset.UtcNow;
            var revision = new SubmittedProposal
            {
                ThreadId = map.ThreadId, AuthorId = reviewer, CreatedAt = now, SubmittedAt = now,
                Change = new MapProposalChange.Rank
                {
                    Requirements = map.Requirements with { MinAccuracy = minimum },
                    Rating = new MapProposalRating { AccStar = map.Rating.AccStar, DiffStar = map.Rating.DiffStar },
                    MapVersions =
                    [
                        new MapProposalVersion
                        {
                            SongDifficultyId = version.SongDifficultyId, PlayModeId = version.PlayModeId,
                            PlayModeName = "Standard", Order = version.Order
                        }
                    ],
                    Categories = [new MapProposalCategory { CategoryId = category.Id, Name = category.Info.Name }],
                    Achievements = []
                }
            };

            db.MapProposals.Add(revision);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            await using var scope = provider.CreateAsyncScope();
            var review = scope.ServiceProvider.GetRequiredService<MapProposalReviewService>();
            var edit = minimum.HasValue ? "require 90%" : "remove minimum";
            var measurement = runs == 1 ? $"{label} {edit}" : $"{label} {edit} {run}";

            await MeasureEditAsync(measurement, commands, async () =>
                {
                    var response = await review.AcceptAsync(
                        map.ContextId, revision.Id, reviewer, true);

                    if (response is not MapProposalReviewService.ReviewResponse.Accepted accepted
                        || accepted.RankedMapId != map.Id || accepted.AddedDifficultyIds.Length != 0)
                        throw new InvalidOperationException($"Unexpected review result {response}");
                }, queue.DrainAsync,
                () => verify(category.Id, minimum));
        }
    }

    private static async Task VerifyMapRevisionAsync(ServerDbContext db, CategoryId categoryId, Accuracy? minimum)
    {
        var scores = await db.RankedScores.Where(x => x.RankedMapId == _map).ToArrayAsync();

        (await db.RankedMaps.SingleAsync(x => x.Id == _map)).Requirements.MinAccuracy.Should().Be(minimum);
        scores.Should().HaveCount(2 * BenchmarkMembers);

        if (minimum is null)
        {
            scores.OfType<ValidRankedScore>().Should().HaveCount(scores.Length)
                .And.OnlyContain(x => x.IsSelected && x.Rank == 1 && x.RawPoints == 120);
            await VerifyMemberBenchmarkAsync(db);
            return;
        }

        scores.OfType<InvalidRankedScore>().Should().HaveCount(scores.Length)
            .And.OnlyContain(x => x.InvalidReason == InvalidRankedScore.EInvalidReason.MinAccuracyRequirements);

        var firstPool = await db.MemberAchievementStats.Where(x => x.AchievementId == new AchievementId(1))
            .ToArrayAsync();
        var members = await db.ContextMembers.ToArrayAsync();
        var points = (await db.MemberPointStats.ToArrayAsync()).ToLookup(x => x.PlayerId);
        var balances = await db.MemberCategoryXp.Where(x => x.CategoryId == categoryId)
            .ToDictionaryAsync(x => x.PlayerId);
        var multiplier = WeightingSettings.Default.Multiplier;

        firstPool.Should().HaveCount(BenchmarkMembers)
            .And.OnlyContain(x => !x.IsEarned && x.PassCount == MapsPerLevel - 1);
        members.Should().HaveCount(BenchmarkMembers);

        foreach (var member in members)
        {
            var levels = 1 + (member.PlayerId.Value - 1) % BenchmarkLevels;

            // The context loses one pass and one completion. Only the pass also credited the category.
            member.Xp.Should().Be(Xp.TryCreate(levels * 25 - 7.5f).Value);
            balances[member.PlayerId].Xp.Should().Be(Xp.TryCreate(levels * 5 - 2.5f).Value);
            points[member.PlayerId].Should().HaveCount(10);

            foreach (var stat in points[member.PlayerId])
            {
                var passes = levels * MapsPerLevel / (stat.CategoryId is null ? 1 : 4);

                if (stat.CategoryId is null || stat.CategoryId == categoryId) passes--;

                var expected = stat.PointId == _point
                    ? 120 * passes
                    : 120 * (1 - Math.Pow(multiplier, passes)) / (1 - multiplier);

                stat.PassCount.Should().Be(passes);
                stat.Points.Should().BeApproximately((float)expected, 0.001f);
            }
        }
    }
}