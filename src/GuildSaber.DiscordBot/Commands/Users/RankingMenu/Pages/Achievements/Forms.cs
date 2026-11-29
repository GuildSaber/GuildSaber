using System.Globalization;
using CSharpFunctionalExtensions;
using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.DiscordBot.Core.Extensions;
using GuildSaber.DiscordBot.Core.Handlers;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;

namespace GuildSaber.DiscordBot.Commands.Users;

public partial class UserModuleSlash
{
    [ComponentInteraction("ranking_achievement_appearance:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public async Task ShowRankingAchievementAppearanceAsync(ContextId contextId, string sessionId)
    {
        if (await GetRankingAchievementEditorAsync(contextId, sessionId) is not { } editor) return;

        await RespondWithModalAsync($"ranking_achievement_appearance_save:{contextId},{sessionId}",
            new RankingAchievementAppearanceModal
            {
                Name = editor.Definition.Info.Name,
                Color = $"#{(uint)editor.Definition.Info.Color:X8}"
            });
    }

    [ModalInteraction("ranking_achievement_appearance_save:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task SaveRankingAchievementAppearanceAsync(
        ContextId contextId, string sessionId, RankingAchievementAppearanceModal modal)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId,
            request => ApplyAchievementAppearance(request, modal));

    [ComponentInteraction("ranking_achievement_rule:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public async Task ShowRankingAchievementRuleAsync(ContextId contextId, string sessionId)
    {
        if (await GetRankingAchievementEditorAsync(contextId, sessionId) is not { } editor) return;

        var args = $"{contextId},{sessionId}";
        await (editor.Definition.Requirement switch
        {
            Requirement.RankedMapList list => RespondWithModalAsync(
                $"ranking_achievement_maps_save:{args}", new RankingAchievementMapListModal
                {
                    PassCount = list.RequiredPassCount.ToString(CultureInfo.InvariantCulture)
                }),
            Requirement.DiffStar diff => RespondWithModalAsync(
                $"ranking_achievement_stars_save:{args}", new RankingAchievementStarModal
                {
                    Title = "Difficulty-star rule",
                    Minimum = diff.MinStar.ToString(),
                    Maximum = diff.MaxStar?.ToString(),
                    PassCount = diff.RequiredPassCount.ToString(CultureInfo.InvariantCulture)
                }),
            Requirement.AccStar acc => RespondWithModalAsync(
                $"ranking_achievement_stars_save:{args}", new RankingAchievementStarModal
                {
                    Title = "Accuracy-star rule",
                    Minimum = acc.MinStar.ToString(),
                    Maximum = acc.MaxStar?.ToString(),
                    PassCount = acc.RequiredPassCount.ToString(CultureInfo.InvariantCulture)
                }),
            Requirement.XpThreshold threshold => RespondWithModalAsync(
                $"ranking_achievement_threshold_save:{args}",
                new RankingAchievementThresholdModal { RequiredXp = threshold.RequiredXp.ToString() }),
            Requirement.Milestone => ShowRankingAchievementPrerequisitesAsync(contextId, sessionId)
        });
    }

    [ModalInteraction("ranking_achievement_threshold_save:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task SaveRankingAchievementThresholdAsync(
        ContextId contextId, string sessionId, RankingAchievementThresholdModal modal)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId, request =>
            request.Requirement is Requirement.XpThreshold threshold
                ? Xp.TryParse(modal.RequiredXp).Map(xp => request with
                {
                    Requirement = threshold with { RequiredXp = xp }
                })
                : Failure<SaveAchievement>("Choose an XP threshold achievement."));

    [ComponentInteraction("ranking_achievement_prerequisites:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public async Task ShowRankingAchievementPrerequisitesAsync(ContextId contextId, string sessionId)
    {
        if (await GetRankingAchievementEditorAsync(contextId, sessionId) is not { } editor) return;
        var prerequisites = editor.Definition.PrerequisiteGroups?.FirstOrDefault();
        await RespondWithModalAsync($"ranking_achievement_prerequisites_save:{contextId},{sessionId}",
            new RankingAchievementPrerequisiteModal
            {
                RequiredCount = (prerequisites?.RequiredCount ?? 0).ToString(CultureInfo.InvariantCulture),
                AchievementIds = string.Join(", ", prerequisites?.AchievementIds ?? [])
            });
    }

    [ModalInteraction("ranking_achievement_prerequisites_save:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task SaveRankingAchievementPrerequisitesAsync(
        ContextId contextId, string sessionId, RankingAchievementPrerequisiteModal modal)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId, request =>
        {
            if (!int.TryParse(modal.RequiredCount, out var count) || count < 0
                                                                  || !TryReadIds(modal.AchievementIds, out var ids) ||
                                                                  count > ids.Length
                                                                  || count == 0 && ids.Length > 0)
                return Failure<SaveAchievement>("Enter distinct positive IDs and a valid required count.");
            var remaining = (request.PrerequisiteGroups ?? []).Skip(1);
            return request with
            {
                PrerequisiteGroups = count == 0
                    ? [.. remaining]
                    : [new PrerequisiteGroup(count, ids.Select(id => new AchievementId(id)).ToArray()), .. remaining]
            };
        });

    [ComponentInteraction("ranking_achievement_map_pool:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public async Task ShowRankingAchievementMapPoolAsync(ContextId contextId, string sessionId)
    {
        if (await GetRankingAchievementEditorAsync(contextId, sessionId) is not { } editor) return;
        var filter = (editor.Definition.Requirement as Requirement.Pass)?.CategoryFilter;
        await RespondWithModalAsync($"ranking_achievement_map_pool_save:{contextId},{sessionId}",
            new RankingAchievementMapPoolModal
            {
                CategoryMatch = filter?.GetType().Name ?? nameof(CategoryFilter.AllMaps),
                CategoryIds = string.Join(", ", filter.CategoryIds)
            });
    }

    [ModalInteraction("ranking_achievement_map_pool_save:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task SaveRankingAchievementMapPoolAsync(
        ContextId contextId, string sessionId, RankingAchievementMapPoolModal modal)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId, request =>
        {
            if (request.Requirement is not Requirement.Pass pass || !TryReadIds(modal.CategoryIds, out var ids))
                return Failure<SaveAchievement>("Select a map-based achievement and enter distinct category IDs.");

            CategoryFilter? filter = modal.CategoryMatch.Trim().ToLowerInvariant() switch
            {
                "allmaps" when ids.Length == 0 => new CategoryFilter.AllMaps(),
                "uncategorized" when ids.Length == 0 => new CategoryFilter.Uncategorized(),
                "anytagged" when ids.Length == 0 => new CategoryFilter.AnyTagged(),
                "anyselected" when ids.Length > 0 => new CategoryFilter.AnySelected(
                    Array.ConvertAll(ids, id => new CategoryId(id))),
                "allselected" when ids.Length > 0 => new CategoryFilter.AllSelected(
                    Array.ConvertAll(ids, id => new CategoryId(id))),
                _ => null
            };
            return filter is not null
                ? request with { Requirement = pass with { CategoryFilter = filter } }
                : Failure<SaveAchievement>(
                    "Choose a category match mode and supply IDs for AnySelected or AllSelected.");
        });

    [ModalInteraction("ranking_achievement_stars_save:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task SaveRankingAchievementStarsAsync(
        ContextId contextId, string sessionId, RankingAchievementStarModal modal)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId,
            request => ApplyAchievementStars(request, modal));

    [ModalInteraction("ranking_achievement_maps_save:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task SaveRankingAchievementMapListAsync(
        ContextId contextId, string sessionId, RankingAchievementMapListModal modal)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId, request =>
            request.Requirement is Requirement.RankedMapList list && uint.TryParse(modal.PassCount, out var count)
                ? request with { Requirement = list with { RequiredPassCount = count } }
                : Failure<SaveAchievement>("The required pass count must be a whole number from 0 to 4294967295."));

    [ComponentInteraction("ranking_achievement_xp:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public async Task ShowRankingAchievementXpAsync(ContextId contextId, string sessionId)
    {
        if (await GetRankingAchievementEditorAsync(contextId, sessionId) is not { } editor) return;

        await RespondWithModalAsync($"ranking_achievement_xp_save:{contextId},{sessionId}",
            new RankingAchievementXpModal
            {
                UnlockXp = editor.Definition.CompletionReward?.Amount.ToString() ?? "0",
                PerPassXp = (editor.Definition.Requirement as Requirement.Pass)?.PerPassXp?.ToString()
                            ?? string.Empty
            });
    }

    [ModalInteraction("ranking_achievement_xp_save:*,*")]
    [PermissionHandler.RequirePermissionAttributeSlash(
        MemberResponses.EPermission.RankingTeam | MemberResponses.EPermission.GuildLeader, matchAny: true)]
    public Task SaveRankingAchievementXpAsync(
        ContextId contextId, string sessionId, RankingAchievementXpModal modal)
        => UpdateRankingAchievementEditorAsync(contextId, sessionId, request =>
        {
            if (!Xp.TryParse(modal.UnlockXp).TryGetValue(out var completion, out var error))
                return Failure<SaveAchievement>(error);
            var requirement = request.Requirement;
            if (requirement is Requirement.Pass pass)
            {
                if (string.IsNullOrWhiteSpace(modal.PerPassXp))
                    requirement = pass with { PerPassXp = null };
                else if (Xp.TryParse(modal.PerPassXp).TryGetValue(out var perPass, out error))
                    requirement = pass with { PerPassXp = perPass };
                else
                    return Failure<SaveAchievement>(error);
            }
            else if (!string.IsNullOrWhiteSpace(modal.PerPassXp))
            {
                return Failure<SaveAchievement>("Per-pass XP needs a map-based achievement.");
            }

            return request with
            {
                Requirement = requirement,
                CompletionReward = completion > default(Xp)
                    ? new CompletionXpReward(completion, request.CompletionReward?.CategoryId)
                    : null
            };
        });

    private static Result<SaveAchievement> ApplyAchievementAppearance(
        SaveAchievement request, RankingAchievementAppearanceModal modal)
    {
        var colorText = modal.Color.Trim().TrimStart('#');
        if (string.IsNullOrWhiteSpace(modal.Name) || colorText.Length is not (6 or 8)
                                                  || !uint.TryParse(colorText, NumberStyles.HexNumber,
                                                      CultureInfo.InvariantCulture, out var color))
            return Failure<SaveAchievement>("Enter a name and a hexadecimal color such as #52FF17 or #FF52FF17.");

        return request with
        {
            Info = new AchievementInfo(modal.Name.Trim(),
                unchecked((int)(colorText.Length == 6 ? color | 0xFF000000 : color)))
        };
    }

    private static Result<SaveAchievement> ApplyAchievementStars(SaveAchievement request,
                                                                 RankingAchievementStarModal modal)
    {
        if (!TryDraftNumber(modal.Minimum, out var min)
            || min is not { } minimum
            || !TryDraftNumber(modal.Maximum, out var maximum)
            || maximum <= minimum
            || !uint.TryParse(modal.PassCount, out var count))
            return Failure<SaveAchievement>(
                "Star bounds must be finite, non-negative numbers. The upper bound must exceed the lower bound, " +
                "or be blank for no upper limit. The required pass count must be a whole number from 0 to 4294967295.");

        return request.Requirement switch
        {
            Requirement.DiffStar diff => request with
            {
                Requirement = new Requirement.DiffStar(DifficultyStar.CreateUnsafe(minimum), count,
                    maximum is { } max ? DifficultyStar.CreateUnsafe(max) : null, diff.CategoryFilter, diff.PerPassXp)
            },
            Requirement.AccStar acc => request with
            {
                Requirement = new Requirement.AccStar(AccuracyStar.CreateUnsafe(minimum), count,
                    maximum is { } max ? AccuracyStar.CreateUnsafe(max) : null, acc.CategoryFilter, acc.PerPassXp)
            },
            _ => Failure<SaveAchievement>("Open the achievement's completion rule to edit it.")
        };
    }

    private static bool TryReadIds(string? text, out int[] ids)
    {
        var entries = (text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        ids = new int[entries.Length];
        for (var index = 0; index < entries.Length; index++)
            if (!int.TryParse(entries[index], out ids[index]) || ids[index] <= 0)
                return false;
        return ids.Distinct().Count() == ids.Length;
    }
}

public class RankingAchievementAppearanceModal : IModal
{
    public string Title => "Name and color";

    [InputLabel("Name")]
    [ModalTextInput("name", maxLength: 32)]
    public string Name { get; set; } = "";

    [InputLabel("Color", "Hexadecimal RGB or ARGB, such as #52FF17 or #FF52FF17.")]
    [ModalTextInput("color", maxLength: 9)]
    public string Color { get; set; } = "";
}

public class RankingAchievementStarModal : IModal
{
    public string Title { get; set; } = "Star rule";

    [InputLabel("Minimum stars", "Inclusive lower bound.")]
    [ModalTextInput("minimum", maxLength: 48)]
    public string Minimum { get; set; } = "";

    [InputLabel("Maximum stars", "Exclusive upper bound. Leave blank for no upper limit.")]
    [ModalTextInput("maximum", maxLength: 48)]
    [RequiredInput(false)]
    public string? Maximum { get; set; }

    [InputLabel("Required passes")]
    [ModalTextInput("passes", maxLength: 10)]
    public string PassCount { get; set; } = "";
}

public class RankingAchievementMapListModal : IModal
{
    public string Title => "Map-list rule";

    [InputLabel("Required passes", "Number of associated ranked maps needed for completion.")]
    [ModalTextInput("passes", maxLength: 10)]
    public string PassCount { get; set; } = "";
}

public class RankingAchievementXpModal : IModal
{
    public string Title => "XP rewards";

    [InputLabel("Completion XP", "XP awarded while the achievement is completed and unlocked.")]
    [ModalTextInput("xp", maxLength: 48)]
    public string UnlockXp { get; set; } = "0";

    [InputLabel("XP per pass", "Fixed XP for each qualifying map. Leave blank to disable.")]
    [ModalTextInput("per_pass_xp", maxLength: 48)]
    [RequiredInput(false)]
    public string? PerPassXp { get; set; }
}

public class RankingAchievementThresholdModal : IModal
{
    public string Title => "XP threshold";

    [InputLabel("Required XP")]
    [ModalTextInput("required_xp", maxLength: 48)]
    public string RequiredXp { get; set; } = "0";
}

public class RankingAchievementPrerequisiteModal : IModal
{
    public string Title => "First prerequisite group";

    [InputLabel("Number required", "Use 0 to remove this group.")]
    [ModalTextInput("count", maxLength: 10)]
    public string RequiredCount { get; set; } = "0";

    [InputLabel("Achievement IDs", "Enter comma-separated IDs from this context.")]
    [ModalTextInput("achievement_ids", TextInputStyle.Paragraph)]
    [RequiredInput(false)]
    public string? AchievementIds { get; set; }
}

public class RankingAchievementMapPoolModal : IModal
{
    public string Title => "Map pool category filter";

    [InputLabel("Match mode", "AllMaps, Uncategorized, AnyTagged, AnySelected, or AllSelected.")]
    [ModalTextInput("match", maxLength: 24)]
    public string CategoryMatch { get; set; } = "AllMaps";

    [InputLabel("Category IDs", "Comma-separated IDs for AnySelected or AllSelected. Leave blank for other modes.")]
    [ModalTextInput("category_ids", TextInputStyle.Paragraph)]
    [RequiredInput(false)]
    public string? CategoryIds { get; set; }
}