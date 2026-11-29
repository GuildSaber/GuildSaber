using System.Text.Json;
using AwesomeAssertions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Setup;
using GuildSaber.Api.Transformers;
using GuildSaber.Common.StrongTypes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace GuildSaber.Common.UnitTests.Features.OpenApi;

public class OpenApiTypeMappingTests
{
    private static readonly HttpClient _client = new();

    [Test]
    public async Task StrongTypeMapping_ShouldPreserveExamplesForNullableAndNonNullableIds()
    {
        OpenApiTypeMappings.RegisterGuildSaberTypeMappings();
        await using var services = new ServiceCollection().BuildServiceProvider();
        var transformer = new OpenApiTypeTransformer.TypeTransformer();
        foreach (var (type, expectedType) in new[]
                 {
                     (typeof(DiscordId), JsonSchemaType.String),
                     (typeof(DiscordId?), JsonSchemaType.String | JsonSchemaType.Null)
                 })
        {
            var schema = new OpenApiSchema();
            await transformer.TransformAsync(schema, new OpenApiSchemaTransformerContext
            {
                DocumentName = "v1",
                ParameterDescription = null,
                JsonTypeInfo = JsonSerializerOptions.Default.GetTypeInfo(type),
                JsonPropertyInfo = null,
                ApplicationServices = services
            }, CancellationToken.None);

            schema.Type.Should().Be(expectedType);
            schema.Format.Should().Be("int64");
            schema.Examples.Should().ContainSingle().Which.GetValue<string>().Should().Be("123456789012345678");
        }
    }

    [Test]
    public async Task GeneratedOpenApi_ShouldKeepTheSharedXpSchemaNonNullable()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddApiDefaults();
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.MapOpenApi();
        app.MapPost("/achievement", static (AchievementRequests.SaveAchievement request) => request);
        await app.StartAsync();

        using var document = JsonDocument.Parse(
            await _client.GetStringAsync(new Uri(new Uri(app.Urls.Single()), "/openapi/v1.json")));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        schemas.GetProperty("Xp").GetProperty("type").GetString().Should().Be("number");
        schemas.GetProperty("RequirementXpThreshold").GetProperty("properties").GetProperty("requiredXp")
            .GetProperty("$ref").GetString().Should().Be("#/components/schemas/Xp");
        schemas.GetProperty("RequirementDiffStar").GetProperty("properties").GetProperty("perPassXp")
            .GetProperty("type").EnumerateArray().Select(x => x.GetString()).Should().BeEquivalentTo("null", "number");
    }
}