using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace GuildSaber.Api.Transformers;

public static class OpenApiGlobalProblemDetails
{
    public class GlobalProblemDetailsTransformer : IOpenApiOperationTransformer, IOpenApiDocumentTransformer
    {
        public async Task TransformAsync(
            OpenApiDocument document, OpenApiDocumentTransformerContext context,
            CancellationToken cancellationToken)
        {
            document.Components ??= new OpenApiComponents();
            document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();

            var problemDetailsSchema = await context.GetOrCreateSchemaAsync(
                typeof(ProblemDetails),
                cancellationToken: cancellationToken
            );
            var httpValidationProblemDetailsSchema = await context.GetOrCreateSchemaAsync(
                typeof(HttpValidationProblemDetails),
                cancellationToken: cancellationToken
            );

            problemDetailsSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();
            problemDetailsSchema.Properties["traceId"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String
            };

            httpValidationProblemDetailsSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();
            httpValidationProblemDetailsSchema.Properties["traceId"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String
            };

            document.Components.Schemas["ProblemDetails"] = problemDetailsSchema;
            document.Components.Schemas["HttpValidationProblemDetails"] = httpValidationProblemDetailsSchema;
            AddRateLimitResponse(document);
        }

        public Task TransformAsync(
            OpenApiOperation operation, OpenApiOperationTransformerContext context,
            CancellationToken cancellationToken)
        {
            if (operation.Responses is null)
                return Task.CompletedTask;

            foreach (var response in operation.Responses)
            {
                if (!int.TryParse(response.Key, out var statusCode) || statusCode is < 400 or >= 600)
                    continue;

                var payloads = response.Value.Content;
                var problemDetailsContentValue = null as IOpenApiMediaType;
                var containsProblemDetails = payloads
                    ?.TryGetValue("application/problem+json", out problemDetailsContentValue) ?? false;

                var problemDetailsContent = null as OpenApiMediaType;
                if (problemDetailsContentValue is OpenApiMediaType type)
                    problemDetailsContent = type;

                if (payloads is null || payloads.Count != 0 && !containsProblemDetails)
                    continue;

                if (containsProblemDetails && context.Description.SupportedResponseTypes.Any(type =>
                        type.StatusCode == statusCode && type.Type is { } body && body != typeof(void)
                        && !typeof(ProblemDetails).IsAssignableFrom(body)))
                    continue;

                var isHttpValidationProblemDetails = problemDetailsContent
                    ?.Schema is OpenApiSchemaReference { Reference.Id: "HttpValidationProblemDetails" };

                var problemDetails = isHttpValidationProblemDetails
                    ? TypedResults.ValidationProblem(new Dictionary<string, string[]>()).ProblemDetails
                    : TypedResults.Problem(statusCode: statusCode).ProblemDetails;

                var example = new JsonObject();

                if (!string.IsNullOrEmpty(problemDetails.Type))
                    example["type"] = JsonValue.Create(problemDetails.Type);

                if (!string.IsNullOrEmpty(problemDetails.Title))
                    example["title"] = JsonValue.Create(problemDetails.Title);

                example["status"] = JsonValue.Create(statusCode);

                /* And also include the detail property for native ProblemDetails responses. */
                if (!string.IsNullOrEmpty(problemDetails.Detail) || containsProblemDetails)
                    example["detail"] = JsonValue.Create(problemDetails.Detail);

                example["instance"] = JsonValue.Create(
                    $"{context.Description.HttpMethod} {context.Description.RelativePath}"
                );

                example["traceId"] = JsonValue.Create(
                    "00-0123456789abcdef0123456789abcdef-0123456789abcdef-00"
                );

                if (isHttpValidationProblemDetails)
                    example["errors"] = new JsonObject
                    {
                        ["propertyName"] = new JsonArray(JsonValue.Create("Error message"))
                    };

                if (containsProblemDetails)
                {
                    /* Prevent overwriting the schema example if it already exists,
                     * maybe from a lib or if the user has already defined it. */
                    if (problemDetailsContent!.Schema?.Examples is { Count: > 0 })
                        continue;

                    problemDetailsContent.Schema = new OpenApiSchemaReference(
                        isHttpValidationProblemDetails ? "HttpValidationProblemDetails" : "ProblemDetails",
                        context.Document
                    );
                    problemDetailsContent.Example = example;
                    continue;
                }

                operation.Responses[response.Key] = new OpenApiResponse
                {
                    Description = problemDetails.Title,
                    Content = new Dictionary<string, IOpenApiMediaType>
                    {
                        ["application/problem+json"] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchemaReference("ProblemDetails", context.Document),
                            Example = example
                        }
                    }
                };
            }

            return Task.CompletedTask;
        }

        private static void AddRateLimitResponse(OpenApiDocument document)
        {
            const string responseName = "RateLimit";
            const string schemaName = "RateLimitProblemDetails";
            const string mediaType = "application/problem+json";
            var seconds = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Minimum = "1" };
            var retryAfter = new OpenApiHeader
            {
                Description = "Seconds to wait before retrying a request limited by GuildSaber.",
                Schema = seconds
            };

            document.Components!.Schemas![schemaName] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                AllOf = [new OpenApiSchemaReference("ProblemDetails", document)],
                Required = new HashSet<string> { "code", "retryAfterSeconds" },
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["code"] = new OpenApiSchema { Type = JsonSchemaType.String, Enum = ["rate_limit"] },
                    ["retryAfterSeconds"] = seconds
                }
            };

            var rateLimit = new OpenApiSchemaReference(schemaName, document);

            document.Components.Responses ??= new Dictionary<string, IOpenApiResponse>();
            document.Components.Responses[responseName] = new OpenApiResponse
            {
                Description = "Too many requests. Wait for Retry-After before retrying.",
                Headers = new Dictionary<string, IOpenApiHeader> { ["Retry-After"] = retryAfter },
                Content = new Dictionary<string, IOpenApiMediaType>
                {
                    [mediaType] = new OpenApiMediaType { Schema = rateLimit }
                }
            };

            foreach (var path in document.Paths.Values)
            {
                if (path.Operations is null) continue;

                foreach (var operation in path.Operations.Values)
                {
                    if (operation.Responses?.GetValueOrDefault("429") is not OpenApiResponse existing)
                    {
                        operation.Responses?.TryAdd("429", new OpenApiResponseReference(responseName, document));
                        continue;
                    }

                    // Some routes also report provider limits or application-specific quotas.
                    existing.Headers ??= new Dictionary<string, IOpenApiHeader>();
                    existing.Headers.TryAdd("Retry-After", retryAfter);
                    existing.Content ??= new Dictionary<string, IOpenApiMediaType>();

                    if (existing.Content.TryGetValue(mediaType, out var content) && content is OpenApiMediaType problem)
                        problem.Schema = problem.Schema is { } schema
                            ? new OpenApiSchema { AnyOf = [schema, rateLimit] }
                            : rateLimit;
                    else
                        existing.Content.TryAdd(mediaType, new OpenApiMediaType { Schema = rateLimit });
                }
            }
        }
    }

    public static OpenApiOptions AddGlobalProblemDetails(this OpenApiOptions options) => options
        .AddDocumentTransformer<GlobalProblemDetailsTransformer>()
        .AddOperationTransformer<GlobalProblemDetailsTransformer>();
}