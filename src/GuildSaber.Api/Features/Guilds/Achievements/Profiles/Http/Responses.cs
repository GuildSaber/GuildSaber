using System.Text.Json.Serialization;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;

namespace GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http;

public static class AchievementProfileResponses
{
    public sealed record MainLine(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] AchievementLineId? MainLineId);

    public sealed record MemberProfile(bool UsesDefaults, AchievementProfileRequests.Item[] Items);

    public sealed record Configuration(
        AchievementResponses.AchievementEdit[] Achievements,
        AchievementLineResponses.LineDefinition[] Lines,
        AchievementProfileRequests.Defaults Profile);
}