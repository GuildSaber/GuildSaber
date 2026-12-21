using CSharpFunctionalExtensions;

namespace GuildSaber.Database.Models.StrongTypes;

/// <summary>The opaque subject issued by https://cube.community/api/auth.</summary>
public readonly record struct CubeCommunityId
{
    public const int MaxLength = 255;

    private readonly string _value;

    private CubeCommunityId(string value) => _value = value;

    public static Result<CubeCommunityId> TryParse(string? value)
        => string.IsNullOrWhiteSpace(value) || value.Length > MaxLength || value.Any(char.IsControl)
            ? Failure<CubeCommunityId>("Invalid Cube Community subject.")
            : Success(new CubeCommunityId(value));

    internal static CubeCommunityId CreateUnsafe(string value) => new(value);

    public override string ToString() => _value;
}