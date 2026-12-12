using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Contexts;

public sealed class ContextSync
{
    public required GuildId GuildId { get; init; }
    public required ContextId SourceContextId { get; init; }
    public required ContextId TargetContextId { get; init; }
}

public sealed class ContextSyncConfiguration : IEntityTypeConfiguration<ContextSync>
{
    public void Configure(EntityTypeBuilder<ContextSync> builder)
    {
        builder.HasKey(x => x.GuildId);
        builder.Property(x => x.GuildId).ValueGeneratedNever();
        builder.ToTable(table => table.HasCheckConstraint("CK_ContextSyncs_DistinctContexts",
            $"\"{nameof(ContextSync.SourceContextId)}\" <> \"{nameof(ContextSync.TargetContextId)}\""));

        builder.HasOne<Context>().WithMany()
            .HasForeignKey(x => new { x.GuildId, x.SourceContextId })
            .HasPrincipalKey(x => new { x.GuildId, x.Id });
        builder.HasOne<Context>().WithMany()
            .HasForeignKey(x => new { x.GuildId, x.TargetContextId })
            .HasPrincipalKey(x => new { x.GuildId, x.Id });
    }
}