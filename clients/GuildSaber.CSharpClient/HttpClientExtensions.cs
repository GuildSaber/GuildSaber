using System.Net.Http.Headers;

namespace GuildSaber.CSharpClient;

internal static class HttpClientExtensions
{
    internal static async Task<HttpResponseMessage> GetAsync(
        this HttpClient client, Uri uri, AuthenticationHeaderValue? authorization, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = authorization;
        return await client.SendAsync(request, token).ConfigureAwait(false);
    }
}