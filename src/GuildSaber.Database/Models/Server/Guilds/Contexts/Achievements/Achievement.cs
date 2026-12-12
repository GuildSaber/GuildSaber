using GuildSaber.Database.Extensions;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Prerequisites;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements;

public closed class Achievement(
    AchievementId id,
    ContextId contextId,
    AchievementInfo info,
    AchievementDiscordBindings discordBindings,
    Xp completionXp)
{
    public AchievementId Id { get; init; } = id;
    public ContextId ContextId { get; init; } = contextId;

    public AchievementInfo Info { get; set; } = info;
    public AchievementDiscordBindings DiscordBindings { get; set; } = discordBindings;
    public bool HideUntilEarned { get; set; }
    public bool ExcludeFromRankedMaps { get; set; }

    public Xp CompletionXp { get; set; } = completionXp;
    public CategoryId? CompletionXpCategoryId { get; set; }

    public Context Context { get; init; } = null!;
    public IList<AchievementPrerequisiteGroup> PrerequisiteGroups { get; init; } = [];
}

public enum AchievementType : byte
{
    AccStar,
    DiffStar,
    RankedMapList,
    XpThreshold,
    Milestone
}

public class AchievementConfiguration : IEntityTypeConfiguration<Achievement>
{
    public void Configure(EntityTypeBuilder<Achievement> builder)
    {
        builder.HasDiscriminator<AchievementType>("type")
            .HasValue<AccStarAchievement>(AchievementType.AccStar)
            .HasValue<DiffStarAchievement>(AchievementType.DiffStar)
            .HasValue<RankedMapListAchievement>(AchievementType.RankedMapList)
            .HasValue<XpThresholdAchievement>(AchievementType.XpThreshold)
            .HasValue<MilestoneAchievement>(AchievementType.Milestone)
            .IsComplete();

        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.ContextId, x.Id });

        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, value => new AchievementId(value))
            .ValueGeneratedOnAdd();

        builder.ComplexProperty(x => x.Info).Configure(new AchievementInfoConfiguration());
        builder.ComplexProperty(x => x.DiscordBindings).Configure(new AchievementDiscordBindingsConfiguration());
        builder.Property(x => x.HideUntilEarned).HasDefaultValue(false);
        builder.Property(x => x.ExcludeFromRankedMaps).HasDefaultValue(false);

        builder.Property(x => x.CompletionXp)
            .HasConversion<float>(from => from, to => Xp.CreateUnsafe(to).Value);

        builder.ToTable(tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_Achievements_CompletionXp_Range",
                FormattableString.Invariant($"\"CompletionXp\" BETWEEN {Xp.MinValue} AND {Xp.MaxValue:R}"));
            tableBuilder.HasCheckConstraint(
                "CK_Achievements_PerPassXp_Range",
                FormattableString.Invariant($"\"PerPassXp\" BETWEEN {Xp.MinValue} AND {Xp.MaxValue:R}"));
            tableBuilder.HasCheckConstraint(
                "CK_Achievements_RequiredXp_Range",
                FormattableString.Invariant($"\"RequiredXp\" BETWEEN {Xp.MinValue} AND {Xp.MaxValue:R}"));
            tableBuilder.HasCheckConstraint(
                "CK_Achievements_RequiredXp_Type",
                $"""
                 ("type" = {(byte)AchievementType.XpThreshold}) = ("RequiredXp" IS NOT NULL)
                 AND ("RequiredXpCategoryId" IS NULL OR "RequiredXp" IS NOT NULL)
                 """);
            tableBuilder.HasCheckConstraint(
                "CK_Achievements_StarRange",
                "\"MaxStar\" IS NULL OR \"MinStar\" < \"MaxStar\"");
            tableBuilder.HasCheckConstraint(
                "CK_Achievements_PassRule",
                $"""
                 CASE
                     WHEN "type" IN ({(byte)AchievementType.AccStar}, {(byte)AchievementType.DiffStar}, {(byte)AchievementType.RankedMapList}) THEN
                         "RequiredPassCount" IS NOT NULL AND "RequiredPassCount" BETWEEN 0 AND {uint.MaxValue}
                         AND "CategoryMatch" IS NOT NULL
                         AND "CategoryMatch" IN (
                             {(byte)MapPoolCategoryMatch.AllMaps}, {(byte)MapPoolCategoryMatch.Uncategorized},
                             {(byte)MapPoolCategoryMatch.AnyTagged}, {(byte)MapPoolCategoryMatch.AnySelected},
                             {(byte)MapPoolCategoryMatch.AllSelected}
                         )
                         AND ("MinStar" IS NOT NULL) = ("type" <> {(byte)AchievementType.RankedMapList})
                         AND ("MaxStar" IS NULL OR "MinStar" IS NOT NULL)
                     ELSE
                         "type" IN ({(byte)AchievementType.XpThreshold}, {(byte)AchievementType.Milestone})
                         AND "CategoryMatch" IS NULL AND "RequiredPassCount" IS NULL
                         AND "PerPassXp" IS NULL AND "MinStar" IS NULL AND "MaxStar" IS NULL
                 END
                 """);
        });

        builder.HasOne(x => x.Context)
            .WithMany(x => x.Achievements)
            .HasForeignKey(x => x.ContextId);

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(x => new { x.ContextId, x.CompletionXpCategoryId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id })
            .HasConstraintName("FK_Achievements_CompletionXpCategory")
            .OnDelete(DeleteBehavior.ClientNoAction);
    }
}