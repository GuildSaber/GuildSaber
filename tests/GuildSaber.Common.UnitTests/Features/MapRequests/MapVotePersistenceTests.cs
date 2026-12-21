using AwesomeAssertions;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using GuildSaber.Database.Models.Server.MapRequests.Votes;
using GuildSaber.Database.Models.Server.Players;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.StrongTypes;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.MapRequests;

public class MapVotePersistenceTests
{
    [Test]
    public void Vote_ShouldHaveUniqueIdentityAndCascadeFromBothParents()
    {
        using var db = CreateContext();
        var vote = db.Model.FindEntityType(typeof(MapProposalVote))!;

        vote.FindPrimaryKey()!.Properties.Select(x => x.Name).Should().Equal("ProposalId", "PlayerId", "Kind");
        vote.FindProperty(nameof(MapProposalVote.ProposalId))!.GetTypeMapping().Converter!.ProviderClrType.Should()
            .Be(typeof(long));
        vote.FindProperty("PlayerId")!.GetTypeMapping().Converter!.ProviderClrType.Should().Be(typeof(int));

        var relationships = vote.GetForeignKeys().ToArray();
        relationships.Select(x => x.PrincipalEntityType.ClrType)
            .Should().BeEquivalentTo([typeof(MapProposal), typeof(Player)]);

        // Verify that unloaded votes also get deleted by the database, not only by EF's change tracker.
        var sql = db.Database.GenerateCreateScript();
        foreach (var relationship in relationships)
        {
            relationship.IsRequired.Should().BeTrue();
            relationship.DeleteBehavior.Should().Be(DeleteBehavior.Cascade);
            sql.Should().Contain(
                $"FOREIGN KEY (\"{relationship.Properties.Single().Name}\") " +
                $"REFERENCES \"{relationship.PrincipalEntityType.GetTableName()}\" (\"Id\") ON DELETE CASCADE");
        }
    }

    [Test]
    public void DeletingPlayer_ShouldDeleteBothProposalVoteKindsWithoutDeletingAcceptedProposal()
    {
        using var db = CreateContext();
        var timestamp = new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
        var player = new Player
        {
            Id = new PlayerId(1),
            CubeCommunityId = CubeCommunityId.TryParse("player-1").Value,
            Info = new PlayerInfo("Voter", "", "", timestamp),
            Platform = default,
            LinkedAccounts = default,
            SubscriptionInfo = default
        };
        var thread = new MapRequestThread
        {
            Id = new MapRequestThreadId(10),
            ContextId = new ContextId(1),
            CreatedAt = timestamp
        };
        var proposal = new AcceptedProposal
        {
            Id = new MapProposalId(20),
            ThreadId = thread.Id,
            Thread = thread,
            CreatedAt = timestamp,
            SubmittedAt = timestamp,
            AcceptedAt = timestamp,
            Change = new MapProposalChange.Rank
            {
                Requirements = new RankedMapRequirements(false, false, null, 0, 0, null),
                Rating = new MapProposalRating
                    { AccStar = AccuracyStar.CreateUnsafe(1), DiffStar = DifficultyStar.CreateUnsafe(1) }
            }
        };
        var communityVote = new CommunityProposalVote
        {
            ProposalId = proposal.Id,
            Proposal = proposal,
            PlayerId = player.Id,
            Player = player,
            IsPositive = true,
            VotedAt = timestamp
        };
        var rankingTeamVote = new RankingTeamProposalVote
        {
            ProposalId = proposal.Id,
            Proposal = proposal,
            PlayerId = player.Id,
            Player = player,
            IsPositive = true,
            VotedAt = timestamp
        };
        db.AttachRange(communityVote, rankingTeamVote);

        db.Remove(player);
        db.ChangeTracker.CascadeChanges();

        db.Entry(communityVote).State.Should().Be(EntityState.Deleted);
        db.Entry(rankingTeamVote).State.Should().Be(EntityState.Deleted);
        db.Entry(thread).State.Should().Be(EntityState.Unchanged);
        db.Entry(proposal).State.Should().Be(EntityState.Unchanged);
        proposal.AcceptedAt.Should().Be(timestamp);
    }

    [Test]
    public void ProposalVoteHierarchy_ShouldMapReasonOnlyOnRankingTeamVariant()
    {
        using var db = CreateContext();
        var vote = db.Model.FindEntityType(typeof(MapProposalVote))!;
        var community = db.Model.FindEntityType(typeof(CommunityProposalVote))!;
        var rankingTeam = db.Model.FindEntityType(typeof(RankingTeamProposalVote))!;

        vote.FindDiscriminatorProperty()!.IsShadowProperty().Should().BeTrue();
        community.GetDiscriminatorValue().Should().Be((byte)0);
        rankingTeam.GetDiscriminatorValue().Should().Be((byte)1);
        community.GetTableName().Should().Be(vote.GetTableName());
        rankingTeam.GetTableName().Should().Be(vote.GetTableName());

        vote.FindProperty(nameof(RankingTeamProposalVote.Reason)).Should().BeNull();
        community.FindProperty(nameof(RankingTeamProposalVote.Reason)).Should().BeNull();
        rankingTeam.FindProperty(nameof(RankingTeamProposalVote.Reason))!.IsNullable.Should().BeTrue();

        db.Database.GenerateCreateScript().Should().Contain(
            "CHECK ((\"Kind\" = 0 AND \"Reason\" IS NULL) OR \"Kind\" = 1)");
    }

    private static ServerDbContext CreateContext()
        => new(new DbContextOptionsBuilder<ServerDbContext>()
            .UseNpgsql("Host=localhost;Port=1;Database=model-test;Username=test;Password=test").Options);
}