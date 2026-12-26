using CSharpFunctionalExtensions;

namespace GuildSaber.CSharpClient.Routes.Guilds;

internal static class RequestBatch
{
    internal static async Task<Result<IEnumerable<TValue>>> GetAsync<TItem, TValue>(
        IEnumerable<TItem> source, Func<TItem, CancellationToken, Task<Result<TValue>>> get, CancellationToken token)
    {
        // Leave capacity for other requests sharing the same address.
        const int batchSize = 8;
        var items = source.ToArray();
        var values = new List<TValue>(items.Length);

        token.ThrowIfCancellationRequested();
        for (var offset = 0; offset < items.Length; offset += batchSize)
        {
            var batch = items.Skip(offset).Take(batchSize);
            var results = await Task.WhenAll(batch.Select(item => get(item, token))).ConfigureAwait(false);

            token.ThrowIfCancellationRequested();
            foreach (var result in results)
            {
                if (!result.TryGetValue(out var value, out var error)) return Failure<IEnumerable<TValue>>(error);
                values.Add(value);
            }
        }

        return values;
    }
}