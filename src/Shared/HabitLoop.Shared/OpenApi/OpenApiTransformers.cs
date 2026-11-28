using HabitLoop.Shared.Tenancy;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace HabitLoop.Shared.OpenApi;

/// <summary>Adds the "Bearer" JWT scheme so Swagger UI shows an Authorize button.</summary>
internal sealed class BearerSecuritySchemeTransformer : IOpenApiDocumentTransformer
{
    public const string SchemeName = "Bearer";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Paste the token from POST /api/auth/login (without the word 'Bearer').",
        };

        document.Security ??= [];
        document.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(SchemeName, document)] = [],
        });
        return Task.CompletedTask;
    }
}

/// <summary>Documents the required X-Community-Id header on endpoints marked [RequiresCommunity].</summary>
internal sealed class CommunityHeaderOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var needsCommunity = context.Description.ActionDescriptor.EndpointMetadata
            .OfType<RequiresCommunityAttribute>()
            .Any();

        if (needsCommunity)
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = HabitLoopHeaders.CommunityId,
                In = ParameterLocation.Header,
                Required = true,
                Description = "The active community (tenant) ID. You must be a member.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
            });
        }
        return Task.CompletedTask;
    }
}

/// <summary>
/// Copies the controller action's <c>/// &lt;summary&gt;</c> into the operation summary. (.NET 10's built-in XML-comment
/// support is a source generator that only works where <c>AddOpenApi</c> is called, which is this shared library,
/// so each service's comments are read from its XML documentation file instead.)
/// </summary>
internal sealed class XmlDocSummaryOperationTransformer : IOpenApiOperationTransformer
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<System.Reflection.Assembly, IReadOnlyDictionary<string, string>> Docs = new();

    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(operation.Summary)
            && context.Description.ActionDescriptor is Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor action
            && Summaries(action.ControllerTypeInfo.Assembly).TryGetValue(
                $"M:{action.ControllerTypeInfo.FullName}.{action.MethodInfo.Name}", out var summary))
        {
            operation.Summary = summary;
        }
        return Task.CompletedTask;
    }

    /// <summary>"M:Namespace.Controller.Method" (parameters cut off: our controllers have no overloads) → summary text.</summary>
    private static IReadOnlyDictionary<string, string> Summaries(System.Reflection.Assembly assembly) => Docs.GetOrAdd(assembly, a =>
    {
        var path = Path.ChangeExtension(a.Location, ".xml");
        if (string.IsNullOrEmpty(a.Location) || !File.Exists(path))
            return new Dictionary<string, string>();
        return System.Xml.Linq.XDocument.Load(path).Descendants("member")
            .Where(m => ((string?)m.Attribute("name"))?.StartsWith("M:", StringComparison.Ordinal) == true && m.Element("summary") is not null)
            .GroupBy(m => ((string)m.Attribute("name")!).Split('(')[0])
            .ToDictionary(g => g.Key, g => string.Join(' ', g.First().Element("summary")!.Value
                .Split((char[])['\r', '\n', ' '], StringSplitOptions.RemoveEmptyEntries)));
    });
}
