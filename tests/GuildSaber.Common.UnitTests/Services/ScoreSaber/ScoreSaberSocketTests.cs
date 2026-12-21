using System.Net.WebSockets;
using System.Text;
using AwesomeAssertions;
using GuildSaber.Common.Services.ScoreSaber;
using GuildSaber.Common.Services.ScoreSaber.Errors;
using GuildSaber.Common.Services.ScoreSaber.Models.Responses;
using GuildSaber.Common.Services.ScoreSaber.Models.StrongTypes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace GuildSaber.Common.UnitTests.Services.ScoreSaber;

public class ScoreSaberSocketTests : IAsyncDisposable
{
    private readonly ScoreSaberSocketStream _stream = new(new Uri("wss://scoresaber.com/"));

    public ValueTask DisposeAsync() => _stream.DisposeAsync();

    [Test]
    public async Task GetAsyncEnumerator_ShouldReceiveLiveScoresMatchingTheirScoreDetails()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var http = new HttpClient { BaseAddress = new Uri("https://scoresaber.com/") };
        var api = new ScoreSaberApi(http);
        var scores = new HashSet<ScoreSaberScoreId>();

        http.DefaultRequestHeaders.Add("User-Agent", "GuildSaber");

        await foreach (var result in _stream.WithCancellation(timeout.Token))
        {
            if (!result.TryGetValue(out var message, out var error))
                throw new InvalidOperationException(error.ToString());

            _stream.State.Should().Be(WebSocketState.Open);

            if (!(await api.GetScoreAsync(message.Score.Id, timeout.Token))
                .TryGetValue(out var details, out var failure))
                Assert.Fail(failure);

            details.Should().NotBeNull();
            details.Score.Player.Id.Should().Be(message.Score.LeaderboardPlayerInfo.Id);
            details.Score.UnmodifiedScore.Should().Be(message.Score.BaseScore);
            details.Score.CreatedAt.Should().Be(message.Score.TimeSet);
            details.Leaderboard.Id.Should().Be(message.Leaderboard.Id);

            scores.Add(message.Score.Id);

            if (scores.Count == 2) break;
        }

        scores.Should().HaveCount(2);
        _stream.State.Should().Be(WebSocketState.None);
    }

    [Test]
    public async Task GetAsyncEnumerator_ShouldRecoverFromInvalidScoresAndReassembleFragments_AfterEachConnection()
    {
        const string score = """
                             {
                               "commandName": "score",
                               "commandData": {
                                 "score": {
                                   "id": 123, "leaderboardPlayerInfo": { "id": "9151344419390780414" },
                                   "baseScore": 800, "timeSet": "2026-12-01T04:05:06.789Z"
                                 },
                                 "leaderboard": {
                                   "id": 456, "songHash": "_ostFoo",
                                   "difficulty": { "difficulty": 9, "gameMode": "SoloStandard" }
                                 }
                               }
                             }
                             """;
        var builder = WebApplication.CreateBuilder();

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        await using var app = builder.Build();

        app.UseWebSockets();
        app.MapGet("/ws", async context =>
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var bytes = Encoding.UTF8.GetBytes(score);
            var token = context.RequestAborted;

            await socket.SendAsync("Connected to the ScoreSaber WSS"u8.ToArray().AsMemory(),
                WebSocketMessageType.Text, true, token);
            await socket.SendAsync("""{"commandName":"other"}"""u8.ToArray().AsMemory(),
                WebSocketMessageType.Text, true, token);
            await socket.SendAsync(Encoding.UTF8.GetBytes(score.Replace("456", "0")).AsMemory(),
                WebSocketMessageType.Text, true, token);
            await socket.SendAsync(bytes.AsMemory(0, 100), WebSocketMessageType.Text, false, token);
            await socket.SendAsync(bytes.AsMemory(100), WebSocketMessageType.Text, true, token);
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
        });
        await app.StartAsync();

        var uri = new UriBuilder(app.Urls.Single()) { Scheme = "ws" }.Uri;
        await using var stream = new ScoreSaberSocketStream(uri);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        for (var i = 0; i < 2; i++)
        {
            await using var messages = stream.GetAsyncEnumerator(timeout.Token);

            (await messages.MoveNextAsync()).Should().BeTrue();
            messages.Current.FailureShould().BeOfType<ClientWebSocketStreamError.DeserializationError>();

            (await messages.MoveNextAsync()).Should().BeTrue();
            messages.Current.SuccessShould().Match<ScoreSocketMessage>(x =>
                x.Score.Id == 123 && x.Leaderboard.Id == 456 && x.Score.BaseScore == 800);
        }
    }

    [Test]
    public async Task GetAsyncEnumerator_ShouldCompleteGracefully_WhenCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        await using var messages = _stream.GetAsyncEnumerator(cancellation.Token);
        var next = messages.MoveNextAsync();

        await cancellation.CancelAsync();

        (await next).Should().BeFalse();
        _stream.State.Should().Be(WebSocketState.None);
    }

    [Test]
    public async Task GetAsyncEnumerator_ShouldReturnConnectionError_WhenUnableToConnect()
    {
        await using var stream = new ScoreSaberSocketStream(new Uri("wss://scoresaber.invalid/"));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var messages = stream.GetAsyncEnumerator(timeout.Token);

        (await messages.MoveNextAsync()).Should().BeTrue();
        messages.Current.FailureShould().BeOfType<ClientWebSocketStreamError.ConnectionError>();
    }
}