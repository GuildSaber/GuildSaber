using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace GuildSaber.Api.Transformers;

internal static class OpenApiAchievementContracts
{
    private static readonly string[] _discriminatorFamilies =
    [
        "Requirement", "CategoryFilter", "AchievementReference", "Checkpoint", "CheckpointProgress",
        "RequirementProgress", "Item", "ProfileItemProgress", "DeletionReference"
    ];

    internal static OpenApiOptions AddAchievementContracts(this OpenApiOptions options)
    {
        options.CreateSchemaReferenceId = static typeInfo => typeInfo.Type switch
        {
            var type when type == typeof(AchievementLineRequests.Definition) => "AchievementLineDefinition",
            var type when type == typeof(AchievementLineResponses.LineDefinition) =>
                "AchievementLineDefinitionResponse",
            var type when type == typeof(AchievementRequests.PrerequisiteGroup) => "AchievementPrerequisiteGroup",
            // Keep nullable value types at their use sites so they cannot widen a shared required schema.
            var type when Nullable.GetUnderlyingType(type) is not null => null,
            _ => OpenApiOptions.CreateDefaultSchemaReferenceId(typeInfo)
        };
        options.AddDocumentTransformer(static (document, _, _) =>
        {
            if (document.Components?.Schemas is not { } schemas)
                return Task.CompletedTask;

            foreach (var family in _discriminatorFamilies)
                if (schemas.TryGetValue(family, out var schema)
                    && schema.Discriminator is { Mapping: { } variants } discriminator)
                    foreach (var reference in variants.Values)
                        if (reference.Target is OpenApiSchema variant)
                            (variant.Required ??= new HashSet<string>()).Add(discriminator.PropertyName!);

            return Task.CompletedTask;
        });
        return options;
    }
}