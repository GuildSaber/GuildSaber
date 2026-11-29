namespace GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;

public static class CategoryResponses
{
    public readonly record struct Category(
        CategoryId Id,
        ContextId ContextId,
        GuildId GuildId,
        CategoryInfo Info
    );

    public readonly record struct CategoryInfo(
        string Name,
        string Description
    );
}