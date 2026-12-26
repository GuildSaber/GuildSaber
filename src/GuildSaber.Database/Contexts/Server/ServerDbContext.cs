using GuildSaber.Database.Extensions;
using GuildSaber.Database.Models.Server.Auth;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Prerequisites;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Profiles;
using GuildSaber.Database.Models.Server.Guilds.Boosts;
using GuildSaber.Database.Models.Server.Guilds.Contexts;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using GuildSaber.Database.Models.Server.Guilds.Members;
using GuildSaber.Database.Models.Server.Guilds.Points;
using GuildSaber.Database.Models.Server.Guilds.ScoreVerdicts;
using GuildSaber.Database.Models.Server.Hardware;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Snapshots;
using GuildSaber.Database.Models.Server.MapRequests.Votes;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions;
using GuildSaber.Database.Models.Server.RankedMaps.MapVersions.PlayModes;
using GuildSaber.Database.Models.Server.RankedScores;
using GuildSaber.Database.Models.Server.Scores;
using GuildSaber.Database.Models.Server.Songs;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties.GameModes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace GuildSaber.Database.Contexts.Server;

public class ServerDbContext : DbContext
{
    public ServerDbContext(DbContextOptions<ServerDbContext> options) : base(options) { }
    public ServerDbContext() { }

    public DbSet<Guild> Guilds { get; set; }
    public DbSet<Context> Contexts { get; set; }
    public DbSet<ContextSync> ContextSyncs { get; set; }
    public DbSet<Achievement> Achievements { get; set; }
    public DbSet<AchievementPrerequisiteGroup> AchievementPrerequisiteGroups { get; set; }
    public DbSet<AchievementPrerequisite> AchievementPrerequisites { get; set; }
    public DbSet<AchievementLine> AchievementLines { get; set; }
    public DbSet<LegacyAchievementLineImport> LegacyAchievementLineImports { get; set; }
    public DbSet<AchievementLineCheckpoint> AchievementLineCheckpoints { get; set; }
    public DbSet<ContextMainAchievementLine> ContextMainAchievementLines { get; set; }
    public DbSet<ContextProfileItem> ContextProfileItems { get; set; }
    public DbSet<MemberAchievementProfile> MemberAchievementProfiles { get; set; }
    public DbSet<MemberProfileItem> MemberProfileItems { get; set; }
    public DbSet<ContextMember> ContextMembers { get; set; }

    public DbSet<Member> Members { get; set; }
    public DbSet<GuildApplication> GuildApplications { get; set; }
    public DbSet<GuildModerationEntry> GuildModerationEntries { get; set; }
    public DbSet<MemberPointStat> MemberPointStats { get; set; }
    public DbSet<MemberAchievementStat> MemberAchievementStats { get; set; }
    public DbSet<MemberCategoryXp> MemberCategoryXp { get; set; }

    public DbSet<Boost> Boosts { get; set; }
    public DbSet<Point> Points { get; set; }
    public DbSet<Category> Categories { get; set; }

    public DbSet<Player> Players { get; set; }
    public DbSet<PlayerNotification> PlayerNotifications { get; set; }
    public DbSet<ConsumedCubeCommunityTicket> ConsumedCubeCommunityTickets { get; set; }
    public DbSet<Session> Sessions { get; set; }

    public DbSet<RankedMap> RankedMaps { get; set; }
    public DbSet<RankedMapPointCurve> RankedMapPointCurves { get; set; }
    public DbSet<MapVersion> MapVersions { get; set; }
    public DbSet<PlayMode> PlayModes { get; set; }

    public DbSet<MapRequestThread> MapRequestThreads { get; set; }
    public DbSet<MapRequestThreadBoost> MapRequestThreadBoosts { get; set; }

    public DbSet<MapProposal> MapProposals { get; set; }
    public DbSet<MapProposalChange> MapProposalChanges { get; set; }
    public DbSet<MapProposalVersion> MapProposalVersions { get; set; }
    public DbSet<MapProposalCategory> MapProposalCategories { get; set; }
    public DbSet<MapProposalAchievement> MapProposalAchievements { get; set; }
    public DbSet<MapProposalVote> MapProposalVotes { get; set; }

    public DbSet<GuildScoreVerdict> GuildScoreVerdicts { get; set; }
    public DbSet<AbstractScore> Scores { get; set; }
    public DbSet<ScoreSaberScore> ScoreSaberScores { get; set; }
    public DbSet<BeatLeaderScore> BeatLeaderScores { get; set; }

    public DbSet<Hmd> Hmds { get; set; }
    public DbSet<Controller> Controllers { get; set; }

    public DbSet<PendingMapRank> PendingMapRanks { get; set; }
    public DbSet<RankedScore> RankedScores { get; set; }
    public DbSet<ScoredRankedScore> ScoredRankedScores { get; set; }
    public DbSet<PointGivingRankedScore> PointGivingRankedScores { get; set; }
    public DbSet<ValidRankedScore> ValidRankedScores { get; set; }
    public DbSet<InvalidRankedScore> InvalidRankedScores { get; set; }
    public DbSet<PendingRankedScore> PendingRankedScores { get; set; }
    public DbSet<AcceptedRankedScore> AcceptedRankedScores { get; set; }
    public DbSet<RefusedRankedScore> RefusedRankedScores { get; set; }

    public DbSet<Song> Songs { get; set; }
    public DbSet<SongDifficulty> SongDifficulties { get; set; }
    public DbSet<GameMode> GameModes { get; set; }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Conventions.Remove<ComplexTypeAttributeConvention>();
        configurationBuilder.Conventions.Add(services => new EFCoreComplexTypeConventionColumnNameShortener(
            services.GetRequiredService<ProviderConventionSetBuilderDependencies>())
        );
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        const string serverModelsNamespace = "GuildSaber.Database.Models.Server";
        builder.ApplyConfigurationsFromAssembly(typeof(ServerDbContext).Assembly, x =>
            x.Namespace is { } ns
            && (ns == serverModelsNamespace || ns.StartsWith(serverModelsNamespace + ".", StringComparison.Ordinal)));

        base.OnModelCreating(builder);
    }
}