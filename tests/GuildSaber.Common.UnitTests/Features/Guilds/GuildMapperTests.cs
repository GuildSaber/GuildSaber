using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Common.UnitTests.Features.PointCurves;
using GuildSaber.Database.Models.Server.Guilds.Contexts.Categories;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Common.UnitTests.Features.Guilds;

public class GuildMapperTests
{
    [Test]
    public async Task GuildProjection_ShouldExpandTheCategoryMapper()
    {
        await using var database = await PointCurveTestDatabase.CreateAsync();
        var dbContext = database.Context;
        var category = new Category
        {
            ContextId = new ContextId(2),
            GuildId = new GuildId(2),
            Info = CategoryInfo.TryCreate("Jumps", "Jump maps").Value
        };
        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync();

        var guild = await dbContext.Guilds
            .Where(x => x.Id == category.GuildId)
            .Select(GuildMappers.MapGuildExtendedExpression)
            .SingleAsync();

        guild.Categories.Should().ContainSingle().Which.Should().Be(category.Map());
    }
}