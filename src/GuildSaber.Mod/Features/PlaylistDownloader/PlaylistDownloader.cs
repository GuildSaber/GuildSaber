using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.CSharpClient;
using GuildSaber.CSharpClient.Routes.Guilds.Achievements.Playlists;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses;
using static GuildSaber.Api.Features.Guilds.Achievements.Lines.Http.AchievementLineResponses;
using static GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http.PlaylistRequests;

namespace GuildSaber.Mod.Features.PlaylistDownloader;

public class PlaylistDownloader(Func<GuildSaberClient> getClient, GuildSaberManager manager, Logger logger)
{
    private const string CoverFileName = "cover.png";

    public bool IsDownloading { get; private set; }

    /// <summary>
    /// Event called when the whole download is completed
    /// </summary>
    public event Action<int, int>? EventPlaylistsDownloadCompleted;

    /// <summary>
    /// Event called for every unique playlists
    /// </summary>
    public event Action<string, string, bool>? EventUniquePlaylistDownloadCompleted;

    public async Task<Line[]> GetLinesAsync(ContextId contextId, CancellationToken token)
    {
        var achievements = getClient().Achievements;
        if (!(await achievements.GetLinesAsync(contextId, token)).TryGetValue(out var catalog, out var error))
            throw new InvalidOperationException(error);

        var lines = new List<Line>();
        foreach (var summary in catalog?.Lines ?? [])
        {
            if (!(await achievements.GetLineAsync(contextId, summary.Id, token)).TryGetValue(out var line, out error))
                throw new InvalidOperationException(error);
            if (line is not null)
                lines.Add(line);
        }

        return lines.ToArray();
    }

    public async Task DownloadPlaylistsAsync(
        ContextId contextId, Line[] lines, PlaylistFilter filter, AchievementLineId? lineId = null,
        int firstCheckpoint = 1, int? lastCheckpoint = null)
    {
        if (IsDownloading) throw new InvalidOperationException("Already downloading playlists");
        if (manager.State is not GuildSaberRuntimeState.Ready(var snapshot) || snapshot.CurrentContextId != contextId)
            throw new InvalidOperationException("GuildSaber is not ready to download playlists.");

        var client = getClient();
        IsDownloading = true;

        try
        {
            var currentGuildExtended = snapshot.CurrentGuildExtended;
            var contextPlaylistsPath = GetContextPlaylistsPath(currentGuildExtended.Guild, snapshot.CurrentContext);
            var checkpointCount = lastCheckpoint is { } last ? last - firstCheckpoint + 1 : int.MaxValue;
            var (successfulPlaylists, failedPlaylists) = (0, 0);

            Directory.CreateDirectory(contextPlaylistsPath);
            await DownloadCoverAsync(
                client,
                client.Guilds.GetLogoUrl(currentGuildExtended.Guild.Id),
                contextPlaylistsPath
            );

            foreach (var line in lines.Where(x => lineId is null || x.Id == lineId))
            {
                var achievements = line.Checkpoints.Skip(firstCheckpoint - 1).Take(checkpointCount)
                    .OfType<Checkpoint.Visible>().Select(x => x.Achievement).Where(PlaylistUtilities.HasPlaylist)
                    .ToArray();
                if (achievements.Length == 0) continue;

                var path = Path.Combine(contextPlaylistsPath,
                    $"{PlaylistUtilities.SanitizeFileName(line.Name)} [{line.Id}]");
                Directory.CreateDirectory(path);
                await DownloadCoverAsync(client, client.Achievements.GetLineCoverUrl(line.Id), path);
                await DownloadGroupAsync(line.Name, path, achievements);
            }

            if (lineId is null && firstCheckpoint == 1 && lastCheckpoint is null)
            {
                if (!(await client.Achievements.GetByContextIdAsync(contextId))
                    .TryGetValue(out var achievements, out var error))
                    throw new InvalidOperationException(error);

                var checkpointIds = lines.SelectMany(x => x.Checkpoints).OfType<Checkpoint.Visible>()
                    .Select(x => x.Achievement.Id).ToHashSet();
                await DownloadGroupAsync("Standalone", contextPlaylistsPath, (achievements ?? [])
                    .Where(x => !checkpointIds.Contains(x.Id) && PlaylistUtilities.HasPlaylist(x)));
            }

            IsDownloading = false;
            EventPlaylistsDownloadCompleted?.Invoke(successfulPlaylists, failedPlaylists);

            async Task DownloadGroupAsync(string groupName, string path, IEnumerable<AchievementView> achievements)
            {
                foreach (var achievement in achievements)
                {
                    var response = await client.Playlists
                        .GetByAchievementIdAsync(
                            achievement.Id, filter,
                            filter is PlaylistFilter.None ? null : snapshot.PlayerId);

                    if (!response.TryGetValue(out var resultPlaylist, out var error) || resultPlaylist is null)
                    {
                        logger.Error(
                            $"[GuildSaber/PlaylistDownloader] Failed to download playlist for {achievement.Info.Name}: {error}"
                        );

                        failedPlaylists += 1;
                        EventUniquePlaylistDownloadCompleted?.Invoke(
                            groupName, achievement.Info.Name, false);
                        continue;
                    }

                    var playlistFilename = PlaylistUtilities.GetPlaylistFileName(achievement, currentGuildExtended);
                    await client.Playlists.WriteToFileAsync(Path.Combine(path, playlistFilename), resultPlaylist.Value);

                    successfulPlaylists += 1;
                    EventUniquePlaylistDownloadCompleted?.Invoke(
                        groupName, achievement.Info.Name, true);
                }
            }
        }
        finally
        {
            IsDownloading = false;
        }
    }

    public string GetContextPlaylistsPath(GuildResponses.Guild guild, GuildResponses.GuildContext context)
    {
        var name = PlaylistUtilities.SanitizeFileName($"{guild.Info.Name} ({context.Info.Name})");
        return Path.Combine(".", "Playlists", $"{name} [{guild.Id.Value}-{context.Id.Value}]");
    }

    private async Task DownloadCoverAsync(GuildSaberClient client, Uri coverUri, string directoryPath)
    {
        try
        {
            var coverPath = Path.Combine(directoryPath, CoverFileName);
            using var response = await client.HttpClient.GetAsync(coverUri);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                File.Delete(coverPath);
                return;
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.Warn(
                    $"[GuildSaber/PlaylistDownloader] Failed to download cover from {coverUri}: " +
                    $"HTTP {(int)response.StatusCode} ({response.ReasonPhrase})"
                );
                return;
            }

            var imageBytes = await response.Content.ReadAsByteArrayAsync();
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);

            try
            {
                if (!texture.LoadImage(imageBytes, false))
                {
                    logger.Warn(
                        $"[GuildSaber/PlaylistDownloader] Failed to decode cover from {coverUri}"
                    );
                    return;
                }

                var pngBytes = texture.EncodeToPNG();
                if (pngBytes is null || pngBytes.Length == 0)
                {
                    logger.Warn(
                        $"[GuildSaber/PlaylistDownloader] Failed to encode cover from {coverUri} as PNG"
                    );
                    return;
                }

                await using var stream = File.Create(coverPath);
                await stream.WriteAsync(pngBytes, 0, pngBytes.Length);
            }
            finally
            {
                Object.Destroy(texture);
            }
        }
        catch (Exception exception)
        {
            logger.Warn(
                $"[GuildSaber/PlaylistDownloader] Failed to save cover from {coverUri}: {exception}"
            );
        }
    }
}