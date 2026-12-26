using System.Net.Mime;
using Amazon.S3;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Setup;
using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Features.Guilds.Achievements.Services;

public sealed class AchievementStorage(
    AmazonS3Client s3Client,
    IOptions<S3Settings> settings,
    AchievementCoverCache covers)
{
    public async Task<UnitResult<string>> UploadCoverAsync(
        AchievementId achievementId, Stream png, CancellationToken token)
    {
        var result = await s3Client.UploadAsync(settings.Value.BucketName, $"achievements/{achievementId}/cover.png",
            png, MediaTypeNames.Image.Png, token);

        if (result.IsSuccess) covers.Invalidate(achievementId);

        return result;
    }

    public Task<UnitResult<string>> UploadLineCoverAsync(AchievementLineId lineId, Stream png, CancellationToken token)
        => s3Client.UploadAsync(settings.Value.BucketName, $"achievement-lines/{lineId}/cover.png", png,
            MediaTypeNames.Image.Png, token);
}