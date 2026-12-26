using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading.RateLimiting;
using CSharpFunctionalExtensions;
using Discord;
using Discord.Interactions;
using Discord.Net;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Api.Features.Guilds.Members.ContextStats.Http;
using GuildSaber.Api.Features.Players.Http;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Helpers;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.Database.Models.DiscordBot.FlexHistories;
using GuildSaber.Database.Models.StrongTypes;
using GuildSaber.DiscordBot.Core.AutocompleteHandlers;
using GuildSaber.DiscordBot.Core.Extensions;
using GuildSaber.DiscordBot.Core.Handlers;
using GuildSaber.DiscordBot.Settings;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.RankedMaps.Http.RankedMapResponses;
using static GuildSaber.Api.Features.Scores.Http.ScoreResponses;
using static GuildSaber.Api.Features.RankedScores.Http.RankedScoreResponses;
using static GuildSaber.Api.Features.RankedScores.Http.RankedScoreResponses.RankedScore;

namespace GuildSaber.DiscordBot.Commands.Users;

public partial class UserModuleSlash
{
    private static readonly PartitionedRateLimiter<(PlayerId PlayerId, ContextId ContextId)> _flexLimiter =
        PartitionedRateLimiter
            .Create<(PlayerId PlayerId, ContextId ContextId), (PlayerId PlayerId, ContextId ContextId)>(static key
                => RateLimitPartition.GetConcurrencyLimiter(key, static _ => new ConcurrencyLimiterOptions
                {
                    PermitLimit = 1,
                    QueueLimit = 0
                }));

    [SlashCommand("flex", "Show off your progress and claim roles!")]
    public async Task Flex([Autocomplete<ContextAutocompleteHandler>] ContextId contextId)
    {
        var client = Client.Value;

        var (player, guild) = await (
                DeferAsync(),
                GetPlayerAsync().AsTask(),
                GetGuildExtendedAsync().AsTask())
            .WhenAll();
        if (!guild.Contexts.Any(x => x.Id == contextId))
        {
            await FollowupAsync("That context is unavailable in this server.");
            return;
        }

        using var lease = _flexLimiter.AttemptAcquire((player.Id, contextId));
        if (!lease.IsAcquired)
        {
            await FollowupAsync("You already have a flex running in this context.", ephemeral: true);
            return;
        }

        using var publicClient = GuildSaberClient.GetNonAuthenticatedClient(Services);
        var guildId = guild.Guild.Id;
        var (lineCatalog, discordProgress, definitions, categories, contextStats) = await (
                client.Achievements.GetLinesWithCheckpointsAsync(contextId).Unwrap(),
                client.AchievementStats.GetDiscordProgressAtMeAsync(contextId).Unwrap(),
                publicClient.Achievements.GetByContextIdAsync(contextId).Unwrap(),
                client.Categories.GetAllByContextIdAsync(contextId).Unwrap(),
                client.ContextStats.GetByPlayerIdAsync(player.Id, contextId).Unwrap())
            .WhenAll();
        if (discordProgress is null || contextStats is null)
            throw new InteractionHandler.CurrentPlayerDidNotJoinGuildContextException();

        var previousFlexHistory = await DbContext.FlexHistories
            .Include(x => x.PointStats)
            .Where(x => x.PlayerId == player.Id && x.GuildId == guildId && x.ContextId == contextId)
            .OrderByDescending(x => x.Timestamp)
            .FirstOrDefaultAsync();

        var earnedIds = discordProgress.Achievements
            .Where(x => x.IsEarned)
            .Select(x => x.AchievementId)
            .ToArray();
        var lines = lineCatalog?.Lines ?? [];
        var mainCheckpoints =
            lineCatalog?.Lines.FirstOrDefault(x => x.Id == lineCatalog.MainLineId)?.CheckpointIds ?? [];
        var flexHistory = FlexCommand.MakeNewFlexHistory(
            player.Id, guildId, contextId,
            DateTimeOffset.UtcNow,
            discordProgress.MainCheckpointId,
            earnedIds,
            contextStats.Value
        );

        var publicAchievements = (definitions ?? [])
            .Where(x => !x.HideUntilEarned)
            .ToDictionary(x => x.Id);
        var unlockedIds = previousFlexHistory is null
            ? []
            : earnedIds
                .Except(previousFlexHistory.EarnedAchievementIds)
                .Where(publicAchievements.ContainsKey)
                .ToHashSet();
        var coverIds = lines
            .SelectMany(line => line.CheckpointIds ?? [])
            .Where(unlockedIds.Contains)
            .ToHashSet();

        if (flexHistory.GlobalAchievementId is { } current && current != previousFlexHistory?.GlobalAchievementId
                                                           && publicAchievements.ContainsKey(current))
            coverIds.Add(current);
        var covers = (await Task.WhenAll(coverIds.Select(async id =>
                (Id: id, Uri: await FindProgressCoverAsync(client.Achievements.GetCoverUrl(id))))))
            .ToDictionary(x => x.Id, x => x.Uri);

        var requestOptions = new PaginatedRequestOptions<RankedMapRequests.ERankedMapSorter>
        {
            Page = 1,
            PageSize = 100,
            MaxPage = int.MaxValue,
            SortBy = RankedMapRequests.ERankedMapSorter.RankedScoreTime,
            Order = EOrder.Desc
        };

        List<RankedMapWithScores> rankedMapsWithScores = [];
        await foreach (var rankedMapWithScore in Client.Value.RankedMaps.GetAsyncWithScoresAtMeEnumerable(
                               contextId, new RankedMapRequests.Filters(), requestOptions)
                           .SelectMany(x => x.Unwrap()))
        {
            if (rankedMapWithScore.RankedScores.All(x => x.EditedAt < previousFlexHistory?.Timestamp))
                break;

            var rankedMap = rankedMapWithScore.RankedMap;

            rankedMapsWithScores.Add(rankedMapWithScore with
            {
                RankedMap = rankedMap with
                {
                    Achievements = rankedMap.Achievements
                        .Where(x => publicAchievements.ContainsKey(x.Id))
                        .ToArray()
                }
            });
        }

        // A newly attached point can have ranked scores before its member totals are ready.
        var pointNames = guild.PointsLite.ToDictionary(x => x.Id, x => x.Name);

        foreach (var stat in contextStats.Value.SimplePointsWithRank)
            pointNames.TryAdd(stat.PointId, stat.Name);

        var flexMessages = FlexCommand.BuildFlexComponents(player, flexHistory, previousFlexHistory,
            lines, mainCheckpoints, unlockedIds, rankedMapsWithScores, publicAchievements,
            categories, pointNames, EmojiSettings.Value,
            id => covers.GetValueOrDefault(id)
        );

        foreach (var message in flexMessages)
            try
            {
                await FollowupAsync(components: message, allowedMentions: AllowedMentions.None);
            }
            catch (HttpException httpException)
                when (httpException.DiscordCode == DiscordErrorCode.InvalidFormBody)
            {
                foreach (var component in message.Components)
                    await FollowupAsync(components: new ComponentBuilderV2([component]).Build(),
                        allowedMentions: AllowedMentions.None);
            }

        DbContext.FlexHistories.Add(flexHistory);
        await DbContext.SaveChangesAsync();

        // Keep the 20 most recent flexes per player, guild and context.
        await DbContext.FlexHistories
            .Where(x => x.PlayerId == player.Id && x.GuildId == guildId && x.ContextId == contextId)
            .OrderByDescending(x => x.Timestamp)
            .Skip(20)
            .ExecuteDeleteAsync();

        var roleAchievements = discordProgress.Achievements
            .Where(x => x.DiscordRoleId is not null)
            .ToArray();
        var achievementRoleIdsToAssign = roleAchievements
            .Where(x => x.IsEarned)
            .Select(x => (ulong)x.DiscordRoleId!.Value)
            .Distinct()
            .ToArray();
        var achievementRoleIdsToRemove = roleAchievements
            .Select(x => (ulong)x.DiscordRoleId!.Value)
            .Except(achievementRoleIdsToAssign)
            .ToArray();

        var user = await ((IGuild)Context.Guild).GetUserAsync(Context.User.Id);
        var currentRoleIds = user.RoleIds.ToHashSet();
        var expectedRoleIds = currentRoleIds
            .Except(achievementRoleIdsToRemove)
            .Union(achievementRoleIdsToAssign)
            .ToHashSet();

        if (currentRoleIds.SetEquals(expectedRoleIds))
            return;

        try
        {
            await user.AddRolesAsync(achievementRoleIdsToAssign);
            await user.RemoveRolesAsync(achievementRoleIdsToRemove);
        }
        catch (Exception exception)
        {
            await FollowupAsync(
                $"Failed to update your roles.. {EmojiSettings.Value.Sad}\n" +
                $"Maybe they deleted a role without updating the level role bindings? Ask the Ranking Team.\n" +
                $":x: {exception.Message}", ephemeral: true);
            return;
        }

        await FollowupAsync("> Your roles have been updated!");
    }
}

file static class FlexCommand
{
    public static IEnumerable<MessageComponent> BuildFlexComponents(
        PlayerResponses.Player player, FlexHistory flexHistory, FlexHistory? previousFlexHistory,
        AchievementLineResponses.LineSummary[] lines, AchievementId[] mainCheckpoints,
        HashSet<AchievementId> unlockedIds, List<RankedMapWithScores> rankedMapsWithScores,
        Dictionary<AchievementId, AchievementResponses.AchievementView> achievementsById,
        CategoryResponses.Category[] categories, Dictionary<PointId, string> pointNamesById,
        EmojiSettings emojiSettings, Func<AchievementId, Uri?> getAchievementThumbnailUri)
    {
        var builder = new ComponentBuilderV2();
        var previousId = previousFlexHistory?.GlobalAchievementId;
        var currentId = flexHistory.GlobalAchievementId;
        var oldAchievement = previousId is { } oldId
            ? achievementsById.GetValueOrDefault(oldId)
            : null;
        var newAchievement = currentId is { } newId
            ? achievementsById.GetValueOrDefault(newId)
            : null;
        var prevColor = oldAchievement is not null ? Color.FromArgb(oldAchievement.Info.Color) : Color.Default;
        var newColor = newAchievement is not null ? Color.FromArgb(newAchievement.Info.Color) : Color.Default;

        var passedMapContainers = ToRankedScoreContainer(
            rankedMapsWithScores, categories, pointNamesById, emojiSettings);
        foreach (var container in passedMapContainers)
            // Prev color is used to emphasize the achievement change during the flex.
            builder.WithContainer(container.WithAccentColor(prevColor));

        var stringBuilder = new StringBuilder();

        stringBuilder.Append("### ").Append(player.ProfileLink).AppendLine("'s flex");

        var hasChanges = false;
        if (previousFlexHistory is not null)
            foreach (var pointStat in flexHistory.PointStats)
            {
                var oldPointStat = previousFlexHistory.PointStats.FirstOrDefault(x => x.PointId == pointStat.PointId);
                if (oldPointStat is null) continue;

                if (!(Math.Abs(pointStat.Points - oldPointStat.Points) > 0.01f) && pointStat.Rank == oldPointStat.Rank)
                    continue;

                var pointsDiff = pointStat.Points - oldPointStat.Points;
                var rankDiff = pointStat.Rank - oldPointStat.Rank;
                var pointsColor = pointsDiff >= 0 ? "[32m" : "[31m";
                var rankColor = rankDiff <= 0 ? "[32m" : "[31m";

                stringBuilder.AppendLine("```ansi")
                    .Append(' ').Append(pointStat.Points.ToString("0.##", CultureInfo.CurrentCulture)).Append(' ')
                    .Append(pointNamesById[pointStat.PointId]).Append(" ").Append(pointsColor)
                    .Append(pointsDiff.ToString("+0.##;-0.##;0", CultureInfo.CurrentCulture)).AppendLine("[0m")
                    .Append(" #").Append(pointStat.Rank).Append(" ").Append(rankColor)
                    .Append((-rankDiff).ToString("+#;-#;0")).AppendLine("[0m")
                    .AppendLine("```");

                hasChanges = true;
            }

        if (!hasChanges) stringBuilder.Append("\u200B\n");
        if (rankedMapsWithScores.Count > 0)
            stringBuilder.Append("> ").Append(emojiSettings.Congrats)
                .Append(" Congratulations <@").Append(player.PlayerLinkedAccounts.DiscordId).Append("> for those ")
                .Append(rankedMapsWithScores.Count).Append(" maps!");
        else
            stringBuilder.Append("> No new maps since your last flex.");

        builder.WithContainer(content => content
            .WithSection(section => section
                .WithTextDisplay(stringBuilder.ToString())
                .WithAccessory(new ThumbnailBuilder().WithMedia(player.PlayerInfo.AvatarUrl)))
            .WithAccentColor(prevColor));

        foreach (var line in lines)
        {
            var unlocked = (line.CheckpointIds ?? []).Where(unlockedIds.Contains).Select(id => achievementsById[id]);
            foreach (var batch in unlocked.Chunk(4))
                builder.WithContainer(content =>
                {
                    var heading = batch.Length == 1 ? "New achievement unlocked!" : "New achievements unlocked!";
                    content.WithTextDisplay($"## {heading}\n-# {Format.Sanitize(line.Name.ReplaceLineEndings(" "))}");
                    if (batch is [var achievement])
                        content.WithAccentColor(Color.FromArgb(achievement.Info.Color));
                    foreach (var unlockedAchievement in batch)
                        AddAchievement(content, unlockedAchievement.Id, unlockedAchievement.DescribeUnlock(categories));
                });
        }

        if (currentId == previousId
            || previousId is not null && oldAchievement is null
            || currentId is not null && newAchievement is null)
            return BuildMessages();

        var levelSummary = (oldAchievement, newAchievement) switch
        {
            (null, { } achievement) when previousFlexHistory is null =>
                $"## Current achievement\n**{Format.Sanitize(achievement.Info.Name)}**",
            ({ } previousAchievement, null) when mainCheckpoints.Contains(previousAchievement.Id) =>
                $"## Main line checkpoint lost\n**{Format.Sanitize(previousAchievement.Info.Name)}** is no longer earned.",
            ({ } previousAchievement, { } achievement) when
                Array.IndexOf(mainCheckpoints, achievement.Id) is >= 0 and var newPosition
                && Array.IndexOf(mainCheckpoints, previousAchievement.Id) > newPosition =>
                $"## Level down\nYou moved from **{Format.Sanitize(previousAchievement.Info.Name)}**" +
                $" to **{Format.Sanitize(achievement.Info.Name)}**.",
            _ => null
        };

        if (levelSummary is null)
            return BuildMessages();

        builder.WithContainer(content =>
        {
            content.WithAccentColor(newColor);
            if (newAchievement is null)
                content.WithTextDisplay(levelSummary);
            else
                AddAchievement(content, newAchievement.Id, levelSummary);
        });

        return BuildMessages();

        IEnumerable<MessageComponent> BuildMessages()
        {
            var message = new ComponentBuilderV2();
            var count = 0;
            foreach (var container in builder.Components.Cast<ContainerBuilder>())
            {
                var containerCount = 1 + container.ComponentCount();
                if (count + containerCount > ComponentBuilderV2.MaxChildCount)
                {
                    yield return message.Build();
                    message = new ComponentBuilderV2();
                    count = 0;
                }

                message.AddComponent(container);
                count += containerCount;
            }

            yield return message.Build();
        }

        void AddAchievement(ContainerBuilder container, AchievementId id, string text)
        {
            if (getAchievementThumbnailUri(id) is { } cover)
                container.WithSection(section => section.WithTextDisplay(text)
                    .WithAccessory(new ThumbnailBuilder().WithMedia(cover.AbsoluteUri)));
            else
                container.WithTextDisplay(text);
        }
    }

    private static List<ContainerBuilder> ToRankedScoreContainer(
        List<RankedMapWithScores> rankedMapWithScores,
        CategoryResponses.Category[] categories,
        Dictionary<PointId, string> pointNamesById,
        EmojiSettings emojiSettings)
    {
        var containers = new List<ContainerBuilder>();

        // Different point systems can select different scores (and verdicts) on the same map.
        RankedMapWithScores[] OfType<T>() where T : RankedScore
            => rankedMapWithScores.Where(x => x.RankedScores.Any(y => y is T))
                .Select(x => x with { RankedScores = x.RankedScores.Where(y => y is T).ToArray() })
                .ToArray();

        var passedMaps = OfType<ValidRankedScore>();
        var prohibitedMaps = OfType<InvalidRankedScore>();
        var pendingMaps = OfType<PendingRankedScore>();
        var adminConfirmedMaps = OfType<AcceptedRankedScore>();
        var adminRefusedMaps = OfType<RefusedRankedScore>();

        if (passedMaps.Length > 0)
            containers.Add(RankedScoreContainerBuilder(
                title: "### You passed the following maps:\n", passedMaps, categories, pointNamesById,
                emojiSettings,
                take: 15));

        if (prohibitedMaps.Length > 0)
            containers.Add(RankedScoreContainerBuilder(
                title: "### You got scores on invalid states:\n", prohibitedMaps, categories,
                pointNamesById,
                emojiSettings,
                take: 15));

        if (pendingMaps.Length > 0)
            containers.Add(RankedScoreContainerBuilder(
                title: "### You got scores that are pending review:\n", pendingMaps, categories,
                pointNamesById,
                emojiSettings,
                take: 15));

        if (adminConfirmedMaps.Length > 0)
            containers.Add(RankedScoreContainerBuilder(
                title: "### Scores got admin confirmed:\n",
                adminConfirmedMaps, categories,
                pointNamesById,
                emojiSettings,
                take: 15));

        if (adminRefusedMaps.Length > 0)
            containers.Add(RankedScoreContainerBuilder(
                title: "### Scores got admin refused:\n",
                adminRefusedMaps, categories,
                pointNamesById,
                emojiSettings,
                take: 15));

        return containers;
    }

    private static ContainerBuilder RankedScoreContainerBuilder(
        string title, RankedMapWithScores[] rankedMapWithScores,
        CategoryResponses.Category[] categories,
        Dictionary<PointId, string> pointNamesById,
        EmojiSettings emojiSettings,
        int take)
    {
        var stringBuilder = new StringBuilder(title);

        foreach (var rankedMap in rankedMapWithScores.Take(take))
        foreach (var rankedScore in rankedMap.RankedScores)
            stringBuilder.WriteRankedScores(rankedScore, rankedMap.RankedMap, categories, pointNamesById,
                emojiSettings);

        if (rankedMapWithScores.Length > take)
            stringBuilder.AppendLine($"...and {rankedMapWithScores.Length - take} more.");

        return new ContainerBuilder().WithTextDisplay(stringBuilder.ToString());
    }

    private static void WriteRankedScores(
        this StringBuilder stringBuilder, RankedScore rankedScore,
        RankedMap rankedMap,
        CategoryResponses.Category[] categories,
        Dictionary<PointId, string> pointNamesById,
        EmojiSettings emojiSettings)
    {
        var score = rankedScore.Score;
        var version = rankedMap.Versions.First(x => x.Difficulty.Id == score.SongDifficultyId);

        stringBuilder.Append(rankedScore switch
        {
            InvalidRankedScore => ":x: ",
            PendingRankedScore => ":hourglass: ",
            AcceptedRankedScore => emojiSettings.Confirmed,
            RefusedRankedScore => emojiSettings.Refused,
            ValidRankedScore => ":white_check_mark: ",
            _ => throw new UnreachableException()
        });

        stringBuilder.Append(Accuracy.From(
                BaseScore.CreateUnsafe(score.BaseScore).Value,
                MaxScore.CreateUnsafe(version.Difficulty.Stats.MaxScore).Value)
            .Match(accuracy => ((double)accuracy).ToString("N1", CultureInfo.CurrentCulture), _ => "N/A")).Append("% ");

        if (rankedScore.PrevScore is { } prevScore)
        {
            var diff = score.BaseScore - prevScore.BaseScore;
            stringBuilder.Append(" (").Append(diff >= 0 ? "+" : "").Append(diff.ToString("N0")).Append(") ");
        }

        if (rankedScore.Score.Modifiers != RankedMapRequests.EModifiers.None)
            stringBuilder.Append(" | Mods: ").Append(rankedScore.Score.Modifiers).Append(' ');

        stringBuilder.Append("***`").Append(version.Difficulty.Difficulty);

        if (version.Difficulty.GameMode != "Standard")
            stringBuilder.Append(' ').Append(version.Difficulty.GameMode);

        stringBuilder.Append(" - ")
            .Append(version.Song.Info.Name.Replace("`", @"\`").Replace('*', ' ')).Append("`*** ");

        if (rankedMap.Achievements.Length != 0)
        {
            stringBuilder.Append(" in **");
            foreach (var achievement in rankedMap.Achievements)
                stringBuilder.Append(achievement.Info.Name).Append(", ");

            stringBuilder.Remove(stringBuilder.Length - 2, 2).Append("** ");
        }

        if (rankedMap.CategoryIds.Length != 0)
        {
            stringBuilder.Append(" **(");
            foreach (var categoryId in rankedMap.CategoryIds)
            {
                var category = categories.FirstOrDefault(x => x.Id == categoryId);
                if (category.Id == 0) continue;

                stringBuilder.Append(category.Info.Name).Append(", ");
            }

            stringBuilder.Remove(stringBuilder.Length - 2, 2).Append(")** ");
        }

        var pointGivingRawPoints = rankedScore switch
        {
            ValidRankedScore validRankedScore => validRankedScore.RawPoints,
            AcceptedRankedScore acceptedRankedScore => acceptedRankedScore.RawPoints,
            _ => null as float?
        };

        if (pointGivingRawPoints is { } rawPoints)
            stringBuilder.Append('(')
                .Append(rawPoints.ToString("0.##", CultureInfo.CurrentCulture)).Append(' ')
                .Append(pointNamesById.GetValueOrDefault(rankedScore.PointId) ?? $"point #{rankedScore.PointId}")
                .Append(") ");

        stringBuilder.AppendLine(score is Score.BeatLeaderScore { BeatLeaderScoreId: { } blScoreId }
            ? $" [Replay](https://replay.beatleader.com/?scoreId={blScoreId})"
            : null);
    }

    public static FlexHistory MakeNewFlexHistory(
        PlayerId playerId, GuildId guildId, ContextId contextId, DateTimeOffset dateTimeOffset,
        AchievementId? mainCheckpointId, AchievementId[] earnedAchievementIds,
        ContextStatResponses.MemberContextStat contextStats) => new()
    {
        GuildId = guildId,
        PlayerId = playerId,
        ContextId = contextId,
        Timestamp = dateTimeOffset,
        GlobalAchievementId = mainCheckpointId,
        EarnedAchievementIds = earnedAchievementIds,
        PointStats = contextStats.SimplePointsWithRank.Where(x => x.CategoryId is null)
            .Select(x => new FlexHistoryPointStat
            {
                PointId = x.PointId,
                Rank = x.Rank,
                Points = x.Points
            }).ToArray()
    };
}