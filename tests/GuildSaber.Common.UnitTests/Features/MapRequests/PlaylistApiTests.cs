extern alias Client;
using System.Net;
using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using Microsoft.EntityFrameworkCore;
using static Client::GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http.PlaylistRequests;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public partial class MapProposalServiceTests
{
    [Test]
    public async Task Playlist_ShouldReuseOnlyTheCoverAndInvalidateItAfterASuccessfulUpload()
    {
        const string png =
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";
        var cover = Convert.FromBase64String(png);
        var id = new AchievementId(1);
        var status = HttpStatusCode.ServiceUnavailable;
        using var cdn = new RatingHandler(_ => new HttpResponseMessage(status)
        {
            Content = new ByteArrayContent(cover)
        });
        using var storage = new RecordingStorage();
        await using var database = await TestDatabase.CreateAsync();

        await RunApiAsync(database, async (client, _) =>
        {
            var playlists = client.Playlists;

            AsPlayer(client.HttpClient, new PlayerId(1));
            await AcceptSourceAsync(client, new MapProposalId(1));
            client.HttpClient.DefaultRequestHeaders.Remove("X-Test-Player");

            (await playlists.GetByAchievementIdAsync(id, PlaylistFilter.None, null)).Value!.Value.Image
                .Should().BeNull();

            status = HttpStatusCode.OK;
            var original = (await playlists.GetByAchievementIdAsync(id, PlaylistFilter.None, null)).Value!.Value;
            var filtered = (await playlists.GetByAchievementIdAsync(id, PlaylistFilter.NoneWithPassedScores,
                new PlayerId(1))).Value!.Value;

            original.Image.Should().Be($"data:image/png;base64,{png}");
            var song = original.Songs.Should().ContainSingle().Which;

            song.Hash.Should().Be(new string('a', 40));
            var difficulty = song.Difficulties.Should().ContainSingle().Which;

            difficulty.Name.Should().Be("ExpertPlus");
            difficulty.Characteristic.Should().Be("Standard");
            filtered.Image.Should().Be(original.Image);
            filtered.Songs.Should().BeEquivalentTo(original.Songs);
            filtered.PlaylistTitle.Should().NotBe(original.PlaylistTitle);
            cdn.RequestUri!.AbsolutePath.Should().Be("/achievements/1/cover.png");
            cdn.RequestCount.Should().Be(2);

            AsPlayer(client.HttpClient, new PlayerId(1));
            storage.UploadStatus = HttpStatusCode.ServiceUnavailable;
            (await client.Achievements.UploadCoverAsync(_source, id, new MemoryStream(cover)))
                .IsFailure.Should().BeTrue();
            (await playlists.GetByAchievementIdAsync(id, PlaylistFilter.None, null)).Value!.Value.Image
                .Should().Be(original.Image);
            cdn.RequestCount.Should().Be(2);

            storage.UploadStatus = HttpStatusCode.OK;
            (await client.Achievements.UploadCoverAsync(_source, id, new MemoryStream(cover)))
                .IsSuccess.Should().BeTrue();
            client.HttpClient.DefaultRequestHeaders.Remove("X-Test-Player");
            (await playlists.GetByAchievementIdAsync(id, PlaylistFilter.None, null)).Value!.Value.Image
                .Should().Be(original.Image);
            cdn.RequestCount.Should().Be(3);

            await database.Context.Achievements.ExecuteUpdateAsync(setters =>
                setters.SetProperty(x => x.HideUntilEarned, true));

            (await playlists.GetByAchievementIdAsync(id, PlaylistFilter.None, null)).Value.Should().BeNull();
            cdn.RequestCount.Should().Be(3);
        }, manager: true, storage: storage, coverCdn: cdn);
    }
}