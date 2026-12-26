extern alias Client;
using System.Net;
using AwesomeAssertions;
using Client::GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Common.StrongTypes;
using AchievementView = Client::GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses.AchievementView;
using GuildSaberClient = Client::GuildSaber.CSharpClient.GuildSaberClient;
using PlaylistFilter =
    Client::GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http.PlaylistRequests.PlaylistFilter;
using Requirement = Client::GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests.Requirement;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public class GuildClientBatchTests
{
    private sealed class Handler(HttpStatusCode status) : HttpMessageHandler
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _requests;

        public int Requests => Volatile.Read(ref _requests);
        public void Release() => _release.SetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                                     CancellationToken token)
        {
            Interlocked.Increment(ref _requests);
            await _release.Task.WaitAsync(token);

            return new HttpResponseMessage(status)
            {
                Content = JsonContent.Create(new { playlistTitle = request.RequestUri!.AbsolutePath })
            };
        }
    }

    [Test]
    public async Task PlaylistArchive_ShouldLimitConcurrentDownloadsAndKeepAchievementOrder()
    {
        using var handler = new Handler(HttpStatusCode.OK);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://guildsaber.test/") };
        using var client = new GuildSaberClient(http, http.BaseAddress, null);
        var achievements = Enumerable.Range(1, 50)
            .Select(id => new AchievementView(new AchievementId(id), new ContextId(1),
                new AchievementRequests.AchievementInfo($"Level {id}", 0),
                id == 50 ? new Requirement.Milestone() : new Requirement.RankedMapList(1),
                null, false, null, [], false))
            .ToArray();

        var pending = client.Playlists.GetAsync(achievements, PlaylistFilter.None, null);

        handler.Requests.Should().Be(8);
        handler.Release();
        var result = await pending;

        handler.Requests.Should().Be(49);
        result.Value.Select(item => item.Playlist?.PlaylistTitle).Should()
            .Equal(Enumerable.Range(1, 49).Select(id => $"/achievements/{id}/playlist"));
    }

    [Test]
    [Arguments(HttpStatusCode.NotFound, 9)]
    [Arguments(HttpStatusCode.TooManyRequests, 8)]
    public async Task GuildLookup_ShouldSkipDuplicateIdsAndStopAfterAFailedBatch(HttpStatusCode status, int expected)
    {
        using var handler = new Handler(status);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://guildsaber.test/") };
        using var client = new GuildSaberClient(http, http.BaseAddress, null);
        var ids = Enumerable.Range(1, 9).Select(id => new GuildId(id)).Append(new GuildId(1));

        handler.Release();
        var result = await client.Guilds.GetExtendedByIdsAsync(ids);

        handler.Requests.Should().Be(expected);
        if (status == HttpStatusCode.TooManyRequests) result.Error.Should().Contain("429");
        else result.Value.Should().HaveCount(9).And.OnlyContain(guild => guild == null);
    }

    [Test]
    public async Task GuildLookup_ShouldCancelPendingRequestsBeforeStartingTheNextBatch()
    {
        using var handler = new Handler(HttpStatusCode.OK);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://guildsaber.test/") };
        using var client = new GuildSaberClient(http, http.BaseAddress, null);
        using var cancellation = new CancellationTokenSource();
        var ids = Enumerable.Range(1, 9).Select(id => new GuildId(id));
        var pending = client.Guilds.GetExtendedByIdsAsync(ids, cancellation.Token);

        await cancellation.CancelAsync();
        Func<Task> read = () => pending;

        await read.Should().ThrowAsync<OperationCanceledException>();
        handler.Requests.Should().Be(8);
    }
}