using System.Linq.Expressions;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;

namespace GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;

public static class CategoryMappers
{
    private static Func<Category, CategoryResponses.Category>? _mapCategoryImpl;

    [Expandable(nameof(MapCategoryExpression))]
    public static CategoryResponses.Category Map(this Category self)
        => (_mapCategoryImpl ??= MapCategoryExpression().Compile())(self);

    public static Expression<Func<Category, CategoryResponses.Category>> MapCategoryExpression()
        => self => new CategoryResponses.Category
        {
            Id = self.Id,
            ContextId = self.ContextId,
            GuildId = self.GuildId,
            Info = new CategoryResponses.CategoryInfo
            {
                Name = self.Info.Name,
                Description = self.Info.Description
            }
        };
}