using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;

public sealed class CheckpointXpRange
{
    private CheckpointXpRange(Xp start, Xp current, Xp target)
        => (Start, Current, Target) = (start, current, target);

    public Xp Start { get; }
    public Xp Current { get; }
    public Xp Target { get; }
    public float Range => Target - Start;
    public float Progress => Math.Clamp(Current - Start, 0, Range);
    public float Fraction => Progress / Range;

    public static CheckpointXpRange? Create(RequirementProgress.XpThreshold xp, Xp? previous)
        => xp.CurrentXp < xp.RequiredXp
            ? new CheckpointXpRange(previous is { } start && start < xp.RequiredXp ? start : default,
                xp.CurrentXp, xp.RequiredXp)
            : null;
}