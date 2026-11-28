using HabitLoop.Shared.Api;
using HabitLoop.Shared.Auth;
using HabitLoop.Shared.Json;
using HabitLoop.Shared.Middleware;
using HabitLoop.Shared.OpenApi;
using HabitLoop.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace HabitLoop.Shared.Hosting;

/// <summary>
/// One place that sets up everything every HabitLoop service needs, so all six behave the same:
/// JSON logs, JWT auth, ApiResponse errors, correlation IDs, OpenAPI + Swagger UI and health checks.
/// </summary>
public static class HabitLoopServiceDefaults
{
    /// <summary>Health checks tagged with this are included in <c>/health/ready</c>.</summary>
    public const string ReadyTag = "ready";

    public static WebApplicationBuilder AddHabitLoopDefaults(this WebApplicationBuilder builder, string serviceName)
    {
        var services = builder.Services;
        var config = builder.Configuration;

        DatabaseConnection.Apply(config);

        services.AddSerilog((_, logger) =>
        {
            logger
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
                .ReadFrom.Configuration(config)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Service", serviceName);

            if (config.GetValue("Serilog:PlainText", false))
                logger.WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}");
            else
                logger.WriteTo.Console(new RenderedCompactJsonFormatter());
        });

        services
            .AddControllers()
            .AddJsonOptions(o => HabitLoopJson.Configure(o.JsonSerializerOptions))
            .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = context =>
            {
                var errors = context.ModelState
                    .Where(entry => entry.Value is { Errors.Count: > 0 })
                    .SelectMany(entry => entry.Value!.Errors.Select(e => FormatError(entry.Key, e.ErrorMessage)))
                    .ToList();
                return new BadRequestObjectResult(ApiResponse.Fail("Validation failed.", errors));
            });
        services.ConfigureHttpJsonOptions(o => HabitLoopJson.Configure(o.SerializerOptions));

        services.AddHabitLoopJwtAuth(config);
        services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
        services.AddTransient<CorrelationIdDelegatingHandler>();

        services.AddOpenApi(o =>
        {
            o.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
            o.AddOperationTransformer<CommunityHeaderOperationTransformer>();
            o.AddOperationTransformer<XmlDocSummaryOperationTransformer>();
        });

        services.AddHealthChecks();

        return builder;
    }

    /// <summary>Adds the middleware pipeline in the right order and maps controllers, docs and health.</summary>
    public static WebApplication UseHabitLoopDefaults(this WebApplication app, string serviceName)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseSerilogRequestLogging(o =>
        {
            o.GetLevel = (http, _, ex) =>
                ex is not null || http.Response.StatusCode >= 500 ? LogEventLevel.Error
                : http.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Verbose
                : LogEventLevel.Information;
        });
        app.UseMiddleware<ExceptionHandlingMiddleware>();

        app.UseAuthentication();
        app.UseAuthorization();

        if (app.Configuration.GetValue("Swagger:Enabled", true))
        {
            app.MapOpenApi(); // /openapi/v1.json
            app.UseSwaggerUI(o =>
            {
                o.SwaggerEndpoint("/openapi/v1.json", serviceName);
                o.RoutePrefix = "swagger";
                o.DocumentTitle = $"HabitLoop {serviceName}";
            });
        }

        app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag) })
            .AllowAnonymous();

        app.MapControllers();
        return app;
    }

    private static string FormatError(string key, string message)
    {
        if (string.IsNullOrEmpty(key) || key == "$") return message;
        var name = key.TrimStart('$', '.');
        name = name.Length > 0 ? char.ToLowerInvariant(name[0]) + name[1..] : name;
        return $"{name}: {message}";
    }
}
