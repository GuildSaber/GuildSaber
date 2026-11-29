using System.Linq.Expressions;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using Microsoft.AspNetCore.Http.HttpResults;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementRequests;
using IResult = Microsoft.AspNetCore.Http.IResult;

namespace GuildSaber.Api.Features.Guilds.Achievements.Http;

public static class AchievementMappers
{
    private static Func<Achievement, AchievementResponses.AchievementEdit>? _mapEditImpl;

    private static Expression<Func<Achievement, Requirement>> MapRequirementExpression =>
        achievement => achievement is PassAchievement
            ? MapPassRequirement(achievement is DiffStarAchievement ? AchievementType.DiffStar
                : achievement is AccStarAchievement ? AchievementType.AccStar : AchievementType.RankedMapList,
                ((PassAchievement)achievement).RequiredPassCount, ((PassAchievement)achievement).PerPassXp,
                ((PassAchievement)achievement).CategoryMatch,
                ((PassAchievement)achievement).PoolCategories.OrderBy(x => x.Id).Select(x => x.Id).ToArray(),
                achievement is DiffStarAchievement ? ((DiffStarAchievement)achievement).MinStar : default,
                achievement is DiffStarAchievement ? ((DiffStarAchievement)achievement).MaxStar : null,
                achievement is AccStarAchievement ? ((AccStarAchievement)achievement).MinStar : default,
                achievement is AccStarAchievement ? ((AccStarAchievement)achievement).MaxStar : null)
            : achievement is XpThresholdAchievement
                ? new Requirement.XpThreshold(((XpThresholdAchievement)achievement).RequiredXp,
                    ((XpThresholdAchievement)achievement).RequiredXpCategoryId)
                : new Requirement.Milestone();

    internal static Expression<Func<Achievement, AchievementResponses.AchievementEditPrerequisiteGroup[]>>
        MapPrerequisiteGroupsExpression =>
        achievement => achievement.PrerequisiteGroups
            .OrderBy(group => group.Id)
            .Select(group => new AchievementResponses.AchievementEditPrerequisiteGroup(
                Id: group.Id,
                RequiredCount: group.RequiredCount,
                AchievementIds: group.Prerequisites
                    .OrderBy(x => x.RequiredAchievementId)
                    .Select(x => x.RequiredAchievementId)
                    .ToArray()))
            .ToArray();

    [Expandable(nameof(MapEditExpression))]
    public static AchievementResponses.AchievementEdit MapEdit(this Achievement self)
        => (_mapEditImpl ??= MapEditExpression().Compile())(self);

    public static Expression<Func<Achievement, AchievementResponses.AchievementEdit>> MapEditExpression()
        => achievement => new AchievementResponses.AchievementEdit(
            Id: achievement.Id,
            ContextId: achievement.ContextId,
            Info: new AchievementRequests.AchievementInfo(achievement.Info.Name, achievement.Info.Color.ToArgb()),
            Requirement: MapRequirementExpression.Invoke(achievement),
            DiscordBindings: achievement.DiscordBindings.RoleId != null
                ? new DiscordBindings(achievement.DiscordBindings.RoleId.Value)
                : null,
            HideUntilEarned: achievement.HideUntilEarned,
            CompletionReward: achievement.CompletionXp > default(Xp) || achievement.CompletionXpCategoryId != null
                ? new CompletionXpReward(achievement.CompletionXp, achievement.CompletionXpCategoryId)
                : null,
            PrerequisiteGroups: MapPrerequisiteGroupsExpression.Invoke(achievement));

    private static Requirement.Pass MapPassRequirement(
        AchievementType type, uint requiredPassCount, Xp? perPassXp, MapPoolCategoryMatch match,
        CategoryId[] categories,
        DifficultyStar minDiff, DifficultyStar? maxDiff, AccuracyStar minAcc, AccuracyStar? maxAcc)
    {
        CategoryFilter? filter = match switch
        {
            MapPoolCategoryMatch.AnySelected => new CategoryFilter.AnySelected(categories),
            MapPoolCategoryMatch.AllSelected => new CategoryFilter.AllSelected(categories),
            MapPoolCategoryMatch.Uncategorized => new CategoryFilter.Uncategorized(),
            MapPoolCategoryMatch.AnyTagged => new CategoryFilter.AnyTagged(),
            _ => null
        };
        return type switch
        {
            AchievementType.DiffStar =>
                new Requirement.DiffStar(minDiff, requiredPassCount, maxDiff, filter, perPassXp),
            AchievementType.AccStar => new Requirement.AccStar(minAcc, requiredPassCount, maxAcc, filter, perPassXp),
            _ => new Requirement.RankedMapList(requiredPassCount, filter, perPassXp)
        };
    }

    internal static Expression<Func<Achievement, bool>> VisibleTo(ServerDbContext dbContext, PlayerId? viewer)
        => achievement => !achievement.HideUntilEarned || viewer != null && dbContext.MemberAchievementStats.Any(stat =>
            stat.ContextId == achievement.ContextId && stat.AchievementId == achievement.Id &&
            stat.PlayerId == viewer && stat.IsEarned);

    internal static AchievementResponses.AchievementView ToPublic(
        this AchievementResponses.AchievementEdit achievement,
        IReadOnlyDictionary<AchievementId, string> visibleNames)
        => new(
            Id: achievement.Id,
            ContextId: achievement.ContextId,
            Info: achievement.Info,
            Requirement: achievement.Requirement,
            DiscordBindings: achievement.DiscordBindings,
            HideUntilEarned: achievement.HideUntilEarned,
            CompletionReward: achievement.CompletionReward,
            PrerequisiteGroups: achievement.PrerequisiteGroups
                .Select(group => new AchievementResponses.PrerequisiteGroup(group.RequiredCount, group.AchievementIds
                    .Select(id => MapReference(id, visibleNames)).ToArray())).ToArray());

    internal static AchievementResponses.AchievementReference MapReference(
        AchievementId id, IReadOnlyDictionary<AchievementId, string> visibleNames)
        => visibleNames.TryGetValue(id, out var name)
            ? new AchievementResponses.AchievementReference.Visible(id, name)
            : new AchievementResponses.AchievementReference.Hidden();

    internal static Results<NoContent, NotFound, ProblemHttpResult> ToDeletionResult(
        AchievementService.DeletionResult result)
        => result switch
        {
            AchievementService.DeletionResult.Deleted => TypedResults.NoContent(),
            AchievementService.DeletionResult.NotFound => TypedResults.NotFound(),
            AchievementService.DeletionResult.Blocked(var code, var references) => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "This resource is still referenced",
                detail: "Edit the listed references before retrying the deletion.",
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = code,
                    ["references"] = references.OfType<AchievementResponses.DeletionReference.Prerequisite>()
                        .GroupBy(x => (x.AchievementId, x.Name))
                        .Select(x => new AchievementResponses.AchievementPrerequisiteReference(x.Key.AchievementId,
                            x.Key.Name,
                            [.. x.SelectMany(reference => reference.PrerequisiteIds).Distinct()])).ToArray(),
                    ["mapPoolReferences"] = references.OfType<AchievementResponses.DeletionReference.MapPoolCategory>()
                        .Select(x => new AchievementResponses.AchievementMapPoolCategoryReference(x.AchievementId,
                            x.Name, x.CategoryId)).ToArray(),
                    ["dependencies"] = references
                })
        };

    internal static Results<TSuccess, NotFound, ValidationProblem> ToSaveResult<T, TSuccess>(
        Result<T, AchievementService.SaveError> result, Func<T, TSuccess> onSuccess)
        where TSuccess : IResult
        => result.TryGetValue(out var saved, out var error)
            ? onSuccess(saved)
            : error switch
            {
                AchievementService.SaveError.NotFound => TypedResults.NotFound(),
                AchievementService.SaveError.ValidationFailure(var field, var message)
                    => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] })
            };
}
