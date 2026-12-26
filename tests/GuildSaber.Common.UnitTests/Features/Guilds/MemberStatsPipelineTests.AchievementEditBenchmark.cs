using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;
using Color = System.Drawing.Color;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public partial class MemberStatsPipelineTests
{
    [Test]
    public async Task BenchmarkAchievementEdits()
    {
        Skip.Unless(Environment.GetEnvironmentVariable("GUILDSABER_BENCHMARK") == "1", "Opt-in performance run");

        await using var database = await PointCurveTestDatabase.CreateAsync(true);
        var commands = new CommandCounter();
        await using var provider = Services(database, commands);
        var db = database.Context;
        var context = await PrepareMemberEditsAsync(database, provider);
        var name = "Pool 1";
        uint requiredPasses = MapsPerLevel;

        for (var iteration = 0; iteration <= 3; iteration++)
        {
            // Every member passed this pool. Lowering its reward relocks each member's highest XP checkpoint.
            var reduced = iteration % 2 == 0;
            var reward = Xp.TryCreate(reduced ? 2 : 2.5f).Value;

            await MeasureAsync($"Achievement per-pass XP {iteration}", true);
            name = reduced ? "First pool" : "Pool 1";
            await MeasureAsync($"Achievement rename {iteration}", false);

            // Recheck the definition without changing any member's eligibility.
            requiredPasses = reduced ? MapsPerLevel / 2u : MapsPerLevel;
            await MeasureAsync($"Achievement required passes {iteration}", true);

            Task MeasureAsync(string label, bool refresh)
                => MeasureAchievementEditAsync(db, provider, commands, context.Id, label, refresh,
                    (name, reward, requiredPasses), () => VerifyAchievementEditAsync(db, reduced));
        }
    }

    private static async Task MeasureAchievementEditAsync(
        ServerDbContext db, IServiceProvider provider, CommandCounter commands, ContextId contextId,
        string label, bool refresh, (string Name, Xp Reward, uint RequiredPasses) edit, Func<Task> verify)
    {
        await using var scope = provider.CreateAsyncScope();
        var queue = new CurveQueue();
        var service = new AchievementService(scope.ServiceProvider.GetRequiredService<ServerDbContext>(),
            queue, provider.GetRequiredService<IServiceScopeFactory>());
        var pool = new AchievementId(1);
        var request = new SaveAchievement(new AchievementInfo(edit.Name, Color.White.ToArgb()),
            new Requirement.DiffStar(DifficultyStar.TryCreate(1).Value, edit.RequiredPasses,
                DifficultyStar.TryCreate(2).Value, PerPassXp: edit.Reward),
            CompletionReward: new CompletionXpReward(Xp.TryCreate(5).Value));

        await MeasureEditAsync(label, commands, async () =>
        {
            var result = await service.UpdateAsync(contextId, pool, request, CancellationToken.None);

            if (result.IsFailure) throw new InvalidOperationException(result.Error.ToString());
        }, queue.DrainAsync, async () =>
        {
            queue.Executed.Should().Be(refresh ? 1 : 0);
            var saved = await db.Achievements
                .OfType<DiffStarAchievement>()
                .SingleAsync(x => x.Id == pool);

            saved.Info.Name.Should().Be(edit.Name);
            saved.PerPassXp.Should().Be(edit.Reward);
            saved.RequiredPassCount.Should().Be(edit.RequiredPasses);
            await verify();
        });
    }

    private static async Task VerifyAchievementEditAsync(ServerDbContext db, bool reduced)
    {
        var members = await db.ContextMembers.ToArrayAsync();
        var balances = (await db.MemberCategoryXp.ToArrayAsync()).ToLookup(x => x.PlayerId);
        var stats = (await db.MemberAchievementStats.ToArrayAsync()).ToLookup(x => x.PlayerId);

        members.Should().HaveCount(BenchmarkMembers);
        foreach (var member in members)
        {
            var player = member.PlayerId;
            var levels = 1 + (player.Value - 1) % BenchmarkLevels;
            var checkpoint = new AchievementId(BenchmarkLevels + levels);
            var categoryXp = Xp.TryCreate(levels * 5 - (reduced ? 1 : 0)).Value;

            member.Xp.Should().Be(Xp.TryCreate(levels * 25 - (reduced ? 4 : 0)).Value);
            balances[player].Should().HaveCount(4).And.OnlyContain(x => x.Xp == categoryXp);
            stats[player].Should().HaveCount(levels * 2 - (reduced ? 1 : 0)).And.OnlyContain(x => x.IsEarned);
            stats[player].Any(x => x.AchievementId == checkpoint).Should().Be(!reduced);
            stats[player].Count(x => x.PassCount == MapsPerLevel).Should().Be(levels);
        }
    }
}