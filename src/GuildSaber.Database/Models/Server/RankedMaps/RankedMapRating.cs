using GuildSaber.Database.Extensions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GuildSaber.Database.Models.Server.RankedMaps;

public record RankedMapRating
{
    public required AccuracyStar AccStar { get; set; }
    public required DifficultyStar DiffStar { get; set; }
}

public class RankedMapRatingConfiguration : IComplexPropertyConfiguration<RankedMapRating>
{
    public ComplexPropertyBuilder<RankedMapRating> Configure(ComplexPropertyBuilder<RankedMapRating> builder)
    {
        builder.Property(x => x.AccStar)
            .HasConversion(from => from.Value, to => AccuracyStar.CreateUnsafe(to));
        builder.Property(x => x.DiffStar)
            .HasConversion(from => from.Value, to => DifficultyStar.CreateUnsafe(to));

        return builder;
    }
}