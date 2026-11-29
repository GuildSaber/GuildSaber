using System.Linq.Expressions;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using static GuildSaber.Api.Features.Guilds.Achievements.Lines.Http.AchievementLineResponses;

namespace GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;

public static class AchievementLineMappers
{
    private static Func<AchievementLine, LineDefinition>? _mapImpl;

    public static Expression<Func<Context, LineCatalog>> MapLineCatalogExpression(
        ServerDbContext dbContext, bool includeCheckpoints)
        => context => new LineCatalog(
            MainLineId: context.MainAchievementLine == null ? null : context.MainAchievementLine.LineId,
            Lines: context.AchievementLines
                .OrderBy(line => line.Id)
                .Select(line => new LineSummary(
                    line.Id,
                    line.Name,
                    includeCheckpoints
                        ? line.Checkpoints
                            .Where(checkpoint => dbContext.Achievements.Any(achievement =>
                                achievement.ContextId == checkpoint.ContextId &&
                                achievement.Id == checkpoint.AchievementId && !achievement.HideUntilEarned))
                            .OrderBy(checkpoint => checkpoint.Position)
                            .Select(checkpoint => checkpoint.AchievementId)
                            .ToArray()
                        : null))
                .ToArray());

    [Expandable(nameof(MapExpression))]
    public static LineDefinition Map(this AchievementLine line)
        => (_mapImpl ??= MapExpression().Compile())(line);

    public static Expression<Func<AchievementLine, LineDefinition>> MapExpression()
        => line => new LineDefinition(
            Id: line.Id,
            Name: line.Name,
            AchievementIds: line.Checkpoints
                .OrderBy(x => x.Position)
                .Select(x => x.AchievementId)
                .ToArray());
}