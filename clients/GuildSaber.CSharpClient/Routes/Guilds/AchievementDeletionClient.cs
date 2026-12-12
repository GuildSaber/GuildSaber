using System.Net;
using System.Text.Json;
using CSharpFunctionalExtensions;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses;

namespace GuildSaber.CSharpClient.Routes.Guilds;

public sealed record AchievementDeletionError(string Message, AchievementDeletionConflict? Conflict = null);

internal static class AchievementDeletionClient
{
    internal static async Task<Result<bool, AchievementDeletionError>> ReadAsync(
        HttpResponseMessage response, JsonSerializerOptions jsonOptions, string resource, CancellationToken token)
        => response.StatusCode switch
        {
            HttpStatusCode.NoContent => Success<bool, AchievementDeletionError>(true),
            HttpStatusCode.NotFound => Success<bool, AchievementDeletionError>(false),
            HttpStatusCode.Conflict when (await TryAsync(() => response.Content
                    .ReadFromJsonAsync<AchievementDeletionConflict>(jsonOptions, token), token).ConfigureAwait(false))
                .TryGetValue(out var conflict) && conflict is { Detail.Length: > 0 }
                => Failure<bool, AchievementDeletionError>(new AchievementDeletionError(conflict.Detail,
                    conflict is { Dependencies.Length: > 0 } or { References.Length: > 0 }
                                                             or { MapPoolReferences.Length: > 0 }
                        ? conflict
                        : null)),
            _ => Failure<bool, AchievementDeletionError>(new AchievementDeletionError(
                $"Failed to delete {resource}: {(int)response.StatusCode} ({response.ReasonPhrase})"))
        };
}