using GuildSaber.Database.Models.Server.Scores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.ScoreVerdicts;

public sealed class GuildScoreVerdict
{
    public required GuildId GuildId { get; init; }
    public required ScoreId ScoreId { get; init; }

    public required ScoreVerdictDecision Decision { get; set; }
    public required DateTimeOffset DecidedAt { get; set; }
}

public sealed class GuildScoreVerdictConfiguration : IEntityTypeConfiguration<GuildScoreVerdict>
{
    public void Configure(EntityTypeBuilder<GuildScoreVerdict> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_GuildScoreVerdicts_Decision",
            $"\"{nameof(GuildScoreVerdict.Decision)}\" IN ({(int)ScoreVerdictDecision.Accepted}, {(int)ScoreVerdictDecision.Refused})"));

        builder.HasKey(x => new { x.GuildId, x.ScoreId });

        builder.HasOne<Guild>()
            .WithMany()
            .HasForeignKey(x => x.GuildId);

        builder.HasOne<AbstractScore>()
            .WithMany(x => x.Verdicts)
            .HasForeignKey(x => x.ScoreId);
    }
}