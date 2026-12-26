using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Members.Pipelines;
using GuildSaber.Api.Features.PointCurves;
using GuildSaber.Api.Features.Scores.Pipelines;
using GuildSaber.Api.Queuing;
using GuildSaber.Common.Services.BeatLeader;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.Guilds.ScoreVerdicts;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    [Test]
    [Arguments("Kick")]
    [Arguments("Ban")]
    [Arguments("Leave")]
    public async Task MemberRemoval_ShouldRemoveRankingsAndReapplyVerdictsAfterRejoining(string type)
    {
        await using var database = await TestDatabase.CreateAsync();
        using var profile = CreateApplicantProfile();
        var db = database.Context;
        var leader = new PlayerId(1);
        db.Members.Add(CreateJoinedMember(_applicant));
        db.ContextMembers.AddRange(
            new ContextMember { GuildId = _guild, ContextId = _source, PlayerId = leader },
            new ContextMember { GuildId = _guild, ContextId = _source, PlayerId = _applicant });
        await RunApiAsync(database, async (client, _) =>
        {
            var http = client.HttpClient;
            AsPlayer(http, leader);
            await ConfigureAdmissionAsync(database, requireSubmission: false);
            await AcceptSourceAsync(client, new MapProposalId(1));
            await AddAccuracyCurveAsync(db);
            var context = await db.Contexts.AsTracking().Include(x => x.Points).SingleAsync(x => x.Id == _source);
            var point = await db.Points.AsTracking().SingleAsync();
            point.CurveSettings.Difficulty = new CustomCurve([(32, 100), (0, 100)]);
            point.CurveSettings.AccuracyBonusRatio = 0.25;
            point.CurveSettings.MapCurvePolicy = PointCurvePolicy.ScoreDerivedMapCurve;
            context.Points.Add(point);
            var runnerUp = Play(leader, 90);
            var accepted = Play(_applicant, 105);
            var refused = Play(_applicant, 115);
            db.Scores.AddRange(runnerUp, accepted, refused);
            await db.SaveChangesAsync();
            db.GuildScoreVerdicts.AddRange(
                Verdict(accepted.Id, ScoreVerdictDecision.Accepted),
                Verdict(refused.Id, ScoreVerdictDecision.Refused));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            // Model a worker whose cache is independent of the API instance handling the removal.
            await using var worker = new ServiceCollection()
                .AddLogging()
                .AddHybridCache().Services
                .AddSingleton(TimeProvider.System)
                .AddSingleton<IHeavyBackgroundTaskQueue>(new HeavyBackgroundTaskQueue(16))
                .AddScoped(_ => database.CreateContext())
                .AddScoped<PointCurveService>()
                .AddTransient<ScoreAddOrUpdatePipeline>()
                .AddTransient<MemberStatsPipeline>()
                .AddTransient<MemberAchievementStatsPipeline>()
                .AddTransient<MemberPointStatsPipeline>()
                .BuildServiceProvider();
            await using var scope = worker.CreateAsyncScope();
            var scores = scope.ServiceProvider.GetRequiredService<ScoreAddOrUpdatePipeline>();
            var points = scope.ServiceProvider.GetRequiredService<MemberPointStatsPipeline>();
            await scores.RecalculateAsync(runnerUp, _guild, CancellationToken.None);
            await scores.RecalculateAsync(accepted, _guild, CancellationToken.None);
            await points.ExecuteAsync(_applicant, context);
            (await db.PointGivingRankedScores.SingleAsync(x => x.PlayerId == leader)).Rank.Should().Be(2);
            (await db.RankedScores.CountAsync(x => x.PlayerId == _applicant)).Should().Be(2);
            (await db.MemberPointStats.AnyAsync(x => x.PlayerId == _applicant)).Should().BeTrue();

            if (type == "Leave") AsPlayer(http, _applicant);
            var url = type == "Leave" ? DepartureUrl : ModerationUrl;
            using var response = await http.PostAsJsonAsync(url, new { type, expectedEditedAt = _createdAt });
            response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
            (await db.PointGivingRankedScores.SingleAsync()).Rank.Should().Be(1);
            (await db.Scores.CountAsync()).Should().Be(3);
            (await db.GuildScoreVerdicts.CountAsync()).Should().Be(2);

            await scores.RecalculateAsync(accepted, _guild, CancellationToken.None);
            await points.ExecuteAsync(_applicant, context);
            (await db.RankedScores.SingleAsync()).PlayerId.Should().Be(leader);
            (await db.MemberPointStats.AnyAsync(x => x.PlayerId == _applicant)).Should().BeFalse();

            // The same worker can also cache the absence while the player is out of the guild.
            await scores.ClearPlayerCacheAsync(_applicant);
            (await scores.RecalculateAsync(accepted, null, CancellationToken.None))
                .ImpactedContextsWithPoints.Should().NotContain(x => x.Id == _source);

            if (type == "Ban")
                (await http.PostAsJsonAsync(ModerationUrl, new { type = "Unban", expectedEditedAt = _transitionAt }))
                    .StatusCode.Should().Be(HttpStatusCode.NoContent);
            AsPlayer(http, _applicant);
            (await http.PostAsync(MembersUrl, null)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await scores.RecalculateAsync(accepted, _guild, CancellationToken.None))
                .ImpactedContextsWithPoints.Should().ContainSingle(x => x.Id == _source);
            (await db.RankedScores.SingleAsync(x => x.ScoreId == accepted.Id)).Should()
                .BeOfType<AcceptedRankedScore>().Which.IsSelected.Should().BeTrue();
            (await db.RankedScores.SingleAsync(x => x.ScoreId == refused.Id)).Should().BeOfType<RefusedRankedScore>();
        }, beatLeader: new BeatLeaderApi(profile));

        static BeatLeaderScore Play(PlayerId playerId, int score) => new()
        {
            PlayerId = playerId, SongDifficultyId = new SongDifficulty.SongDifficultyId(1), BeatLeaderScoreId = null,
            BaseScore = BaseScore.CreateUnsafe(score).Value, Modifiers = default, SetAt = _createdAt.AddSeconds(score),
            MaxCombo = 1, IsFullCombo = true, MissedNotes = 0, BadCuts = 0, Statistics = null
        };

        static GuildScoreVerdict Verdict(ScoreId scoreId, ScoreVerdictDecision decision) => new()
        {
            GuildId = _guild, ScoreId = scoreId, Decision = decision, DecidedAt = _createdAt
        };
    }
}