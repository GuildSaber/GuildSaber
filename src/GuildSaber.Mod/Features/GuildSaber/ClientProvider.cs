using System;
using GuildSaber.CSharpClient;
using GuildSaber.Mod.Helpers;

namespace GuildSaber.Mod.Features.GuildSaber;

public sealed class GuildSaberClientProvider(GuildSaberConfig config, Logger logger) : IDisposable
{
    private readonly object _clientLock = new();
    private (GuildSaberClient client, GuildSaberServer server)? _clientData;

    public void Dispose()
    {
        lock (_clientLock)
        {
            _clientData?.client.Dispose();
            _clientData = null;
        }
    }

    public GuildSaberClient GetClient()
    {
        lock (_clientLock)
        {
            var server = config.Server ?? throw new InvalidOperationException("No valid GuildSaber server selected.");
            if (_clientData is { } cached && cached.server == server)
                return cached.client;

            var cdnUri = server.Environment.ToCdnUri();
            logger.Debug($"Creating GuildSaberClient for: {server.ApiUri}, CDN: {cdnUri}");

            var client = new GuildSaberClient(server.ApiUri, cdnUri, authentication: null);

            _clientData?.client.Dispose();
            _clientData = (client, server);

            return _clientData.Value.client;
        }
    }
}