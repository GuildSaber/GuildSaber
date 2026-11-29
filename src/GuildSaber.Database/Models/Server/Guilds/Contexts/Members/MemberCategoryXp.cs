using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Members;

public sealed class MemberCategoryXp
{
    public GuildId GuildId { get; init; }
    public ContextId ContextId { get; init; }
    public PlayerId PlayerId { get; init; }
    public CategoryId CategoryId { get; init; }

    public Xp Xp { get; set; }
}

public sealed class MemberCategoryXpConfiguration : IEntityTypeConfiguration<MemberCategoryXp>
{
    public void Configure(EntityTypeBuilder<MemberCategoryXp> builder)
    {
        builder.HasKey(x => new { x.GuildId, x.ContextId, x.PlayerId, x.CategoryId });
        builder.Property(x => x.Xp).HasConversion<float>(from => from, to => Xp.CreateUnsafe(to).Value);
        builder.HasOne<ContextMember>().WithMany(x => x.CategoryXp)
            .HasForeignKey(x => new { x.GuildId, x.ContextId, x.PlayerId });
        builder.HasOne<Category>().WithMany()
            .HasForeignKey(x => new { x.ContextId, x.CategoryId })
            .HasPrincipalKey(x => new { x.ContextId, x.Id });
    }
}