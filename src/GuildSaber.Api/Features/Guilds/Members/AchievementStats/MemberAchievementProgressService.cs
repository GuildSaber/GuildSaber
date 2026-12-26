using System.Data;
using GuildSaber.Api.Extensions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http;
using GuildSaber.Common.Extra;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Api.Features.Guilds.Members.AchievementStats;

internal sealed class MemberAchievementProgressService(
    ServerDbContext dbContext,
    AchievementProfileService profileService,
    AchievementQueries queries,
    AchievementPoolCounts poolCounts)
{
    private sealed record CategoryBalance(CategoryId CategoryId, Xp Xp);

    private sealed record MemberProgress(
        AchievementLineId? MainLineId,
        Xp? Xp,
        CategoryBalance[] CategoryXp,
        string Snapshot);

    private sealed record AchievementStat(AchievementId Id, bool IsEarned, int? PassCount, bool CanShowTrophy = false);

    public Task<MemberAchievementProgress?> ReadAsync(
        ContextId contextId, PlayerId playerId, PlayerId? viewer, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (service: this, contextId, playerId, viewer),
            static (state, token)
                => state.service.ReadProfileAsync(state.contextId, state.playerId, state.viewer, token),
            token);

    public Task<LineProgressDetail?> ReadLineAsync(
        ContextId contextId, PlayerId playerId, AchievementLineId lineId, PlayerId? viewer, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (service: this, contextId, playerId, lineId, viewer),
            static (state, token) => state.service.ReadLineSnapshotAsync(
                state.contextId, state.playerId, state.lineId, state.viewer, token), token);

    public Task<CheckpointProgress.Visible[]?> ReadAchievementsAsync(
        ContextId contextId, PlayerId playerId, AchievementId? achievementId, PlayerId? viewer,
        CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (service: this, contextId, playerId, achievementId, viewer),
            static (state, token) => state.service.ReadAchievementSnapshotAsync(
                state.contextId, state.playerId, state.achievementId, state.viewer, token), token);

    private async Task<MemberAchievementProgress?> ReadProfileAsync(
        ContextId contextId, PlayerId playerId, PlayerId? viewer, CancellationToken token)
    {
        await using var snapshot =
            await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var member = await ReadMemberAsync(contextId, playerId, token);

        if (member is null
            || await profileService.ReadEffectiveAsync(contextId, playerId, viewer, token) is not { } profile)
            return null;

        var lineIds = profile.Items
            .OfType<AchievementProfileRequests.Item.Line>()
            .Select(x => x.LineId)
            .ToHashSet();

        if (member.MainLineId is { } mainLineId)
            lineIds.Add(mainLineId);

        var lines = lineIds.Count == 0
            ? []
            : await dbContext.AchievementLines
                .Where(x => x.ContextId == contextId && ((IEnumerable<AchievementLineId>)lineIds).Contains(x.Id))
                .Select(x => x.Map())
                .ToArrayAsync(token);
        var pins = profile.Items.OfType<AchievementProfileRequests.Item.Achievement>()
            .Select(x => x.AchievementId).ToArray();

        // Trophies include earned pools outside the profile. Hidden achievements can still determine
        // the subject's current checkpoint, so apply viewer visibility only to the trophy selection.
        var visible = AchievementMappers.VisibleTo(dbContext, viewer);
        var stats = await dbContext.MemberAchievementStats
            .Where(x => x.ContextId == contextId && x.PlayerId == playerId)
            .Select(x => new AchievementStat(x.AchievementId, x.IsEarned, x.PassCount,
                x.IsEarned && x.PassCount > 0 && x.Achievement is PassAchievement && visible.Invoke(x.Achievement)))
            .ToDictionaryAsync(x => x.Id, token);
        var currentIndices = lines.ToDictionary(line => line.Id,
            line => Array.FindLastIndex(line.AchievementIds, id => stats.GetValueOrDefault(id)?.IsEarned == true));
        var selectedIds = pins.Concat(lines.SelectMany(line =>
        {
            var current = currentIndices[line.Id];

            return line.AchievementIds.Skip(Math.Max(0, current)).Take(current < 0 ? 1 : 2);
        })).Distinct().ToArray();

        var definitions = await ReadDefinitionsAsync(contextId, viewer, selectedIds, token);
        var (progress, trophies) = await MapProgressAsync(contextId, definitions, stats, member, viewer, token);
        var lineProgress = new Dictionary<AchievementLineId, LineProgress>(lines.Length);

        foreach (var line in lines)
        {
            var current = currentIndices[line.Id];
            var next = current + 1 < line.AchievementIds.Length
                ? GetCheckpoint(line.AchievementIds[current + 1], progress)
                : null;
            var startXp = line.Id == member.MainLineId &&
                          next is CheckpointProgress.Visible { Requirement: RequirementProgress.XpThreshold xp }
                ? await ReadXpStartAsync(contextId, line.AchievementIds, current, stats, xp, viewer, token)
                : null;

            lineProgress.Add(line.Id, new LineProgress(line.Id, line.Name,
                current < 0 ? null : GetCheckpoint(line.AchievementIds[current], progress), next, startXp));
        }

        var items = new List<ProfileItemProgress>(profile.Items.Length);

        foreach (var item in profile.Items)
            switch (item)
            {
                case AchievementProfileRequests.Item.Achievement(var id)
                    when progress.TryGetValue(id, out var checkpoint):
                    items.Add(new ProfileItemProgress.Achievement(checkpoint));
                    break;
                case AchievementProfileRequests.Item.Line(var id) when lineProgress.TryGetValue(id, out var line):
                    items.Add(new ProfileItemProgress.Line(line));
                    break;
            }

        return new MemberAchievementProgress(
            member.MainLineId is { } main ? lineProgress.GetValueOrDefault(main) : null, items.ToArray(), trophies);
    }

    private async Task<LineProgressDetail?> ReadLineSnapshotAsync(
        ContextId contextId, PlayerId playerId, AchievementLineId lineId, PlayerId? viewer, CancellationToken token)
    {
        await using var snapshot =
            await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var member = await ReadMemberAsync(contextId, playerId, token);

        if (member is null)
            return null;

        var line = await dbContext.AchievementLines
            .Where(x => x.ContextId == contextId && x.Id == lineId)
            .Select(x => x.Map())
            .SingleOrDefaultAsync(token);

        if (line is null)
            return null;

        var definitions = await ReadDefinitionsAsync(contextId, viewer, line.AchievementIds, token);
        var stats = await ReadStatsAsync(contextId, playerId, definitions.Select(x => x.Id).ToArray(), token);
        var (progress, _) = await MapProgressAsync(contextId, definitions, stats, member, viewer, token);

        return new LineProgressDetail(line.Id, line.Name,
            line.AchievementIds.Select(id => GetCheckpoint(id, progress)).ToArray());
    }

    private async Task<CheckpointProgress.Visible[]?> ReadAchievementSnapshotAsync(
        ContextId contextId, PlayerId playerId, AchievementId? achievementId, PlayerId? viewer,
        CancellationToken token)
    {
        await using var snapshot =
            await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var member = await ReadMemberAsync(contextId, playerId, token);

        if (member is null)
            return null;

        var definitions = await ReadDefinitionsAsync(contextId, viewer,
            achievementId is { } id ? [id] : null, token);
        var stats = await ReadStatsAsync(contextId, playerId, definitions.Select(x => x.Id).ToArray(), token);
        var (progress, _) = await MapProgressAsync(contextId, definitions, stats, member, viewer, token);

        return definitions.Select(definition => progress[definition.Id]).ToArray();
    }

    private Task<MemberProgress?> ReadMemberAsync(ContextId contextId, PlayerId playerId, CancellationToken token)
    {
        var snapshot = dbContext.CurrentSnapshot();

        return dbContext.ContextMembers
            .Where(x => x.ContextId == contextId && x.PlayerId == playerId)
            .Select(x => new MemberProgress(
                x.Context.MainAchievementLine == null ? null : x.Context.MainAchievementLine.LineId,
                x.Xp, x.CategoryXp.Select(balance => new CategoryBalance(balance.CategoryId, balance.Xp)).ToArray(),
                snapshot.Single()))
            .SingleOrDefaultAsync(token);
    }

    private IQueryable<Achievement> VisibleAchievements(ContextId contextId, PlayerId? viewer)
        => dbContext.Achievements.Where(x => x.ContextId == contextId)
            .Where(AchievementMappers.VisibleTo(dbContext, viewer));

    private Task<AchievementStatMappers.CheckpointDefinition[]> ReadDefinitionsAsync(
        ContextId contextId, PlayerId? viewer, AchievementId[]? ids, CancellationToken token)
    {
        if (ids is { Length: 0 }) return Task.FromResult<AchievementStatMappers.CheckpointDefinition[]>([]);

        var achievements = VisibleAchievements(contextId, viewer);

        if (ids is not null)
            achievements = achievements.Where(x => ((IEnumerable<AchievementId>)ids).Contains(x.Id));

        return achievements.OrderBy(x => x.Id).AsSingleQuery()
            .Select(AchievementStatMappers.MapCheckpointExpression).ToArrayAsync(token);
    }

    private Task<Dictionary<AchievementId, AchievementStat>> ReadStatsAsync(
        ContextId contextId, PlayerId playerId, AchievementId[] ids, CancellationToken token)
    {
        var prerequisites = dbContext.AchievementPrerequisiteGroups
            .Where(x => x.ContextId == contextId && ((IEnumerable<AchievementId>)ids).Contains(x.AchievementId))
            .SelectMany(x => x.Prerequisites.Select(item => item.RequiredAchievementId));

        return dbContext.MemberAchievementStats
            .Where(x => x.ContextId == contextId && x.PlayerId == playerId &&
                        (((IEnumerable<AchievementId>)ids).Contains(x.AchievementId) ||
                         prerequisites.Contains(x.AchievementId)))
            .Select(x => new AchievementStat(x.AchievementId, x.IsEarned, x.PassCount))
            .ToDictionaryAsync(x => x.Id, token);
    }

    private async Task<(Dictionary<AchievementId, CheckpointProgress.Visible> Progress, TrophiesData Trophies)>
        MapProgressAsync(
            ContextId contextId, AchievementStatMappers.CheckpointDefinition[] definitions,
            Dictionary<AchievementId, AchievementStat> stats, MemberProgress member, PlayerId? viewer,
            CancellationToken token)
    {
        var pools = definitions.Where(x => x.RequiredPassCount is not null).Select(x => x.Id)
            .Concat(stats.Values.Where(x => x.CanShowTrophy).Select(x => x.Id));
        var totals = await poolCounts.ReadAsync(dbContext, contextId, member.Snapshot, pools, token);
        var referenceNames = await queries.ReadVisibleNamesAsync(definitions
            .SelectMany(x => x.PrerequisiteGroups).SelectMany(x => x.AchievementIds), viewer, token);
        var categoryXp = member.CategoryXp.ToDictionary(x => x.CategoryId, x => x.Xp);

        var progress = definitions.ToDictionary(x => x.Id, achievement =>
        {
            var stat = stats.GetValueOrDefault(achievement.Id);
            var missing = achievement.PrerequisiteGroups.Select(group => new PrerequisiteProgress(
                    group.AchievementIds.Count(id => stats.GetValueOrDefault(id)?.IsEarned == true),
                    group.RequiredCount,
                    group.AchievementIds.Where(id => stats.GetValueOrDefault(id)?.IsEarned != true)
                        .Select(id => AchievementMappers.MapReference(id, referenceNames)).ToArray()))
                .Where(group => group.EarnedCount < group.RequiredCount).ToArray();

            return new CheckpointProgress.Visible(
                new CheckpointAchievement(achievement.Id, new AchievementRequests.AchievementInfo(
                    achievement.Name, achievement.Color)),
                stat?.IsEarned == true, achievement.MapRequirement(stat?.PassCount ?? 0,
                    totals.GetValueOrDefault(achievement.Id), member.Xp, categoryXp), missing);
        });

        return (progress, MapTrophies(stats.Values, totals));
    }

    private async Task<Xp?> ReadXpStartAsync(
        ContextId contextId, AchievementId[] line, int current, Dictionary<AchievementId, AchievementStat> stats,
        RequirementProgress.XpThreshold next, PlayerId? viewer, CancellationToken token)
    {
        var preceding = line.Take(current + 1).Reverse()
            .Where(id => stats.GetValueOrDefault(id)?.IsEarned == true).ToArray();
        if (preceding.Length == 0)
            return null;

        var thresholds = await VisibleAchievements(contextId, viewer).OfType<XpThresholdAchievement>()
            .Where(x => ((IEnumerable<AchievementId>)preceding).Contains(x.Id) &&
                        x.RequiredXpCategoryId == next.RequiredXpCategoryId && x.RequiredXp < next.RequiredXp)
            .Select(x => new { x.Id, x.RequiredXp })
            .ToDictionaryAsync(x => x.Id, x => x.RequiredXp, token);
        return preceding.Where(thresholds.ContainsKey).Select(id => (Xp?)thresholds[id]).FirstOrDefault();
    }

    private static TrophiesData MapTrophies(
        IEnumerable<AchievementStat> stats, IReadOnlyDictionary<AchievementId, int> totals)
    {
        Span<int> counts = stackalloc int[5];
        counts.Clear();

        foreach (var stat in stats)
            if (stat.CanShowTrophy && totals[stat.Id] is > 0 and var total &&
                Trophy.GetFromPercentage(stat.PassCount.GetValueOrDefault() / (double)total) is { } trophy)
                counts[(int)trophy]++;

        return new TrophiesData(counts[0], counts[1], counts[2], counts[3], counts[4]);
    }

    private static CheckpointProgress GetCheckpoint(
        AchievementId id, Dictionary<AchievementId, CheckpointProgress.Visible> progress)
        => progress.TryGetValue(id, out var checkpoint) ? checkpoint : new CheckpointProgress.Hidden();
}