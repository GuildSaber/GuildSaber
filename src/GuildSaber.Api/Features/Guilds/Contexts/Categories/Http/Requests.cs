using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;

public static class CategoryRequests
{
    /// <summary>Create a category in a context.</summary>
    /// <param name="Name">Display name, between 2 and 50 characters after trimming.</param>
    /// <param name="Description">Description, between 1 and 256 characters after trimming.</param>
    public readonly record struct CreateCategory(
        [property: Required, JsonRequired] string Name,
        [property: Required, JsonRequired] string Description
    );

    /// <summary>Update a category's name and description.</summary>
    /// <param name="Name">Display name, between 2 and 50 characters after trimming.</param>
    /// <param name="Description">Description, between 1 and 256 characters after trimming.</param>
    public readonly record struct UpdateCategory(
        [property: Required, JsonRequired] string Name,
        [property: Required, JsonRequired] string Description
    );
}