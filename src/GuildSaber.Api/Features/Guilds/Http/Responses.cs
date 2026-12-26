using System.Text.Json.Serialization;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;

namespace GuildSaber.Api.Features.Guilds.Http;

public static class GuildResponses
{
    public sealed record ContextLimit(int Current, int Maximum, int BoostPoints, int RequiredBoostPoints);

    public sealed record ContextSync(ContextId SourceContextId, ContextId TargetContextId);

    public sealed record ContextDeletionPreview(
        ContextId ContextId,
        GuildId GuildId,
        string Name,
        bool IsDefault,
        bool SyncActive,
        int MemberCount,
        int CategoryCount,
        int RankedMapCount,
        int RequestThreadCount,
        int AchievementCount,
        int AchievementLineCount
    );

    /// <param name="Status">HTTP 409.</param>
    /// <param name="Code">One of default_context, context_name_mismatch or context_sync_active.</param>
    /// <param name="Detail">How to resolve the conflict.</param>
    /// <param name="Sync">The linked contexts when sync blocks deletion, otherwise absent.</param>
    public sealed record ContextDeletionConflict(int Status, string Code, string Detail, ContextSync? Sync = null);

    public sealed record RankingsDeletionConflict(int Status, string Detail, AchievementId[] AchievementIds);

    public record GuildInfo(
        string Name,
        string SmallName,
        string Description,
        int Color,
        DateTimeOffset CreatedAt
    );

    /// <param name="RequireSubmission">Require a reviewer to approve eligible players before admission.</param>
    /// <param name="MinRank">Worst allowed BeatLeader rank, inclusive. For example, 1000 allows the top 1000.</param>
    /// <param name="MaxRank">Best allowed BeatLeader rank, inclusive. For example, 100 excludes ranks 1–99.</param>
    /// <param name="MinPP">Minimum BeatLeader performance points, inclusive. Omit for no minimum.</param>
    /// <param name="MaxPP">Maximum BeatLeader performance points, inclusive. Omit for no maximum.</param>
    /// <param name="MinPlayCount">Minimum total plays on BeatLeader. Omit for no minimum.</param>
    /// <param name="AccountAgeUnix">Minimum seconds since the first BeatLeader score. Omit or set to 0 to disable.</param>
    public record GuildRequirements(
        [property: JsonRequired] bool RequireSubmission,
        int? MinRank = null,
        int? MaxRank = null,
        int? MinPP = null,
        int? MaxPP = null,
        int? MinPlayCount = null,
        int? AccountAgeUnix = null
    )
    {
        public IEnumerable<KeyValuePair<string, string[]>> GetValidationErrors()
        {
            if (MinRank is <= 0)
                yield return new KeyValuePair<string, string[]>(nameof(MinRank), ["Rank numbers start at 1."]);
            if (MaxRank is <= 0)
                yield return new KeyValuePair<string, string[]>(nameof(MaxRank), ["Rank numbers start at 1."]);
            else if (MinRank is > 0 && MaxRank > MinRank)
                yield return new KeyValuePair<string, string[]>(nameof(MaxRank),
                    ["The best rank number must be at most the worst rank number."]);

            if (MinPP is < 0)
                yield return new KeyValuePair<string, string[]>(nameof(MinPP),
                    ["Performance points cannot be negative."]);
            if (MaxPP is < 0)
                yield return new KeyValuePair<string, string[]>(nameof(MaxPP),
                    ["Performance points cannot be negative."]);
            else if (MinPP > MaxPP)
                yield return new KeyValuePair<string, string[]>(nameof(MaxPP),
                    ["Maximum PP must be at least minimum PP."]);

            if (MinPlayCount is < 0)
                yield return new KeyValuePair<string, string[]>(nameof(MinPlayCount),
                    ["Play count cannot be negative."]);
            if (AccountAgeUnix is < 0)
                yield return new KeyValuePair<string, string[]>(nameof(AccountAgeUnix),
                    ["Account age cannot be negative."]);
        }
    }

    public record GuildDiscordInfo(
        DiscordGuildId? MainDiscordGuildId,
        string? InviteCode,
        DiscordChannelId? ConfirmedScoreFeedChannelId,
        DiscordChannelId? RefusedScoreFeedChannelId
    );

    public record Guild(
        GuildId Id,
        GuildInfo Info,
        GuildRequirements Requirements,
        EGuildStatus Status,
        GuildDiscordInfo DiscordInfo
    );

    public enum EGuildStatus : byte
    {
        Unverified = 0,
        Verified = 1,
        Featured = 2,
        Private = 3
    }

    public record GuildExtended(
        Guild Guild,
        GuildContext[] Contexts,
        PointLite[] PointsLite,
        CategoryResponses.Category[] Categories
    );

    /// <param name="Id">Point identifier.</param>
    /// <param name="GuildContextId">
    /// The sole attached context, or zero for shared or unattached points. Use each
    /// context's pointIds to resolve all attachments.
    /// </param>
    /// <param name="Name">Point display name.</param>
    public readonly record struct PointLite(
        PointId Id,
        ContextId GuildContextId,
        string Name
    );

    public readonly record struct GuildContext(
        ContextId Id,
        EContextType Type,
        GuildContextInfo Info,
        PointId[] PointIds,
        CategoryId[] CategoryIds
    );

    public readonly record struct GuildContextInfo(
        string Name,
        string Description
    );

    public enum EContextType : byte
    {
        Default = 0,
        Tournament = 1 << 0,
        Temporary = 1 << 1,
        Custom = 1 << 2
    }
}