using System.Net;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Settings;
using GuildSaber.Common.StrongTypes;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GuildSaber.Common.UnitTests.Features.Achievements;

public class AchievementCoverCacheTests
{
    private static readonly AchievementId _id = new(1);
    private static readonly Uri _url = new("https://cdn.test/");

    private static readonly IOptions<LinkSettings> _links = Options.Create(new LinkSettings
    {
        ApiBaseUri = _url, CdnBaseUri = _url, WebsiteBaseUri = _url
    });

    private sealed class Cdn(Func<int, Task<HttpResponseMessage>> respond) : HttpMessageHandler, IHttpClientFactory
    {
        private int _requests;

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => respond(Interlocked.Increment(ref _requests)).WaitAsync(token);
    }

    [Test]
    public async Task Get_ShouldShareDownloadsAndIgnoreStaleResultsAfterAnUpload()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cdn = new Cdn(async request =>
        {
            if (request == 1)
            {
                started.SetResult();
                await release.Task.WaitAsync(token);
            }

            return new HttpResponseMessage { Content = new ByteArrayContent([(byte)request]) };
        });
        await using var services = new ServiceCollection().AddHybridCache().Services.BuildServiceProvider();
        using var covers = new AchievementCoverCache(cdn, _links, services.GetRequiredService<HybridCache>());

        var first = covers.GetAsync(_id, token);
        await started.Task.WaitAsync(token);
        var second = covers.GetAsync(_id, token);

        covers.Invalidate(_id);
        (await covers.GetAsync(_id, token)).Should().Be("data:image/png;base64,Ag==");
        release.SetResult();
        (await first).Should().Be("data:image/png;base64,AQ==");
        (await second).Should().Be("data:image/png;base64,AQ==");
        (await covers.GetAsync(_id, token)).Should().Be("data:image/png;base64,Ag==");
        (await covers.GetAsync(new AchievementId(2), token)).Should().Be("data:image/png;base64,Aw==");
    }

    [Test]
    public async Task Get_ShouldCacheMissingCoversUntilUploadAndRetryFailedDownloads()
    {
        using var cdn = new Cdn(request => Task.FromResult(request switch
        {
            1 => new HttpResponseMessage(HttpStatusCode.NotFound),
            2 => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            3 => new HttpResponseMessage { Content = new ByteArrayContent(new byte[ImageUploadLimits.MaxBytes + 1]) },
            4 => throw new HttpRequestException("CDN unavailable"),
            5 => throw new TaskCanceledException("CDN timeout"),
            _ => new HttpResponseMessage { Content = new ByteArrayContent([1]) }
        }));
        await using var services = new ServiceCollection().AddHybridCache().Services.BuildServiceProvider();
        using var covers = new AchievementCoverCache(cdn, _links, services.GetRequiredService<HybridCache>());

        (await covers.GetAsync(_id, default)).Should().BeNull();
        (await covers.GetAsync(_id, default)).Should().BeNull();
        covers.Invalidate(_id);

        for (var attempt = 0; attempt < 4; attempt++)
            (await covers.GetAsync(_id, default)).Should().BeNull();

        (await covers.GetAsync(_id, default)).Should().Be("data:image/png;base64,AQ==");
    }
}