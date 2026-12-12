using System.Net;
using System.Net.Mime;
using Amazon.S3;
using Amazon.S3.Model;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Setup;
using Microsoft.Extensions.Options;

namespace GuildSaber.Api.Features.Guilds.Contexts.Categories;

public sealed class CategoryStorage(AmazonS3Client s3Client, IOptions<S3Settings> settings)
{
    public Task<UnitResult<string>> UploadLogoAsync(CategoryId categoryId, Stream png, CancellationToken token)
        => s3Client.UploadAsync(settings.Value.BucketName, $"categories/{categoryId}/logo.png", png,
            MediaTypeNames.Image.Png, token);

    internal async Task<UnitResult<string>> CopyLogoAsync(CategoryId sourceId, CategoryId targetId,
                                                          CancellationToken token)
    {
        try
        {
            await s3Client.CopyObjectAsync(new CopyObjectRequest
            {
                SourceBucket = settings.Value.BucketName,
                SourceKey = $"categories/{sourceId}/logo.png",
                DestinationBucket = settings.Value.BucketName,
                DestinationKey = $"categories/{targetId}/logo.png"
            }, token);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            // Categories need not have an uploaded logo.
        }
        catch (AmazonS3Exception exception)
        {
            return UnitResult.Failure($"S3 returned HTTP {(int)exception.StatusCode} while copying the category logo.");
        }
        catch (Exception exception) when (!token.IsCancellationRequested
                                          && exception is HttpRequestException or TimeoutException)
        {
            return UnitResult.Failure("Could not reach S3 while copying the category logo. Try again.");
        }

        return UnitResult.Success<string>();
    }
}