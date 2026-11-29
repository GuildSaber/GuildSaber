using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.Guilds.Achievements.Profiles;

/// <remarks>The presence of a profile records a personal selection, including an empty selection.</remarks>
public sealed class MemberAchievementProfile
{
    public GuildId GuildId { get; init; }
    public ContextId ContextId { get; init; }
    public PlayerId PlayerId { get; init; }
}

public sealed class MemberAchievementProfileConfiguration : IEntityTypeConfiguration<MemberAchievementProfile>
{
    public void Configure(EntityTypeBuilder<MemberAchievementProfile> builder)
    {
        builder.HasKey(x => new { x.GuildId, x.ContextId, x.PlayerId });
        builder.HasOne<ContextMember>().WithOne()
            .HasForeignKey<MemberAchievementProfile>(x => new { x.GuildId, x.ContextId, x.PlayerId });
    }
}