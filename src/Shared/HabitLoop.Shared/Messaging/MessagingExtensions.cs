using Amazon;
using Amazon.EventBridge;
using Amazon.SQS;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HabitLoop.Shared.Messaging;

public static class MessagingExtensions
{
    /// <summary>
    /// Registers <see cref="IEventBus"/> for a publishing service. <c>EventBus:Mode</c> picks the transport:
    /// <c>Local</c> → event-router, <c>EventBridge</c> → AWS, <c>None</c> → nothing sent (tests).
    /// The registered bus never throws (see <see cref="LoggingEventBus"/>).
    /// </summary>
    public static IServiceCollection AddHabitLoopEventBus(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EventBusOptions>().Bind(configuration.GetSection(EventBusOptions.SectionName));
        services.AddScoped<EventFactory>();
        var mode = configuration.GetValue<string>($"{EventBusOptions.SectionName}:Mode") ?? EventBusModes.None;

        switch (mode)
        {
            case EventBusModes.Local:
                services.AddHttpClient<LocalEventBus>((sp, http) =>
                    {
                        var url = sp.GetRequiredService<IOptions<EventBusOptions>>().Value.LocalRouterUrl;
                        if (string.IsNullOrWhiteSpace(url))
                            throw new InvalidOperationException("EventBus:LocalRouterUrl must be set when EventBus:Mode is Local.");
                        http.BaseAddress = new Uri(url.TrimEnd('/') + "/");
                    })
                    .AddStandardResilienceHandler(ConfigureLocalEventBusResilience);
                services.AddScoped<IEventBus>(sp => new LoggingEventBus(
                    sp.GetRequiredService<LocalEventBus>(), mode, sp.GetRequiredService<ILogger<LoggingEventBus>>()));
                break;

            case EventBusModes.EventBridge:
                services.AddSingleton<IAmazonEventBridge>(_ => new AmazonEventBridgeClient(GetRegion(configuration)));
                services.AddSingleton<EventBridgeEventBus>();
                services.AddScoped<IEventBus>(sp => new LoggingEventBus(
                    sp.GetRequiredService<EventBridgeEventBus>(), mode, sp.GetRequiredService<ILogger<LoggingEventBus>>()));
                break;

            case EventBusModes.None:
                services.AddScoped<IEventBus>(sp => new LoggingEventBus(
                    new NullEventBus(), mode, sp.GetRequiredService<ILogger<LoggingEventBus>>()));
                break;

            default:
                throw new InvalidOperationException($"EventBus:Mode must be Local, EventBridge or None (got '{mode}').");
        }

        return services;
    }

    /// <summary>
    /// Registers the consumer side: the dispatcher, and on AWS (when <c>Sqs:QueueUrl</c> is set) the SQS poller.
    /// Locally events arrive at <c>POST /internal/events</c> instead (see <see cref="MapHabitLoopInternalEvents"/>).
    /// </summary>
    public static IServiceCollection AddHabitLoopEventConsumers(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<EventDispatcher>();
        services.AddOptions<SqsOptions>().Bind(configuration.GetSection(SqsOptions.SectionName));

        if (!string.IsNullOrWhiteSpace(configuration.GetValue<string>($"{SqsOptions.SectionName}:QueueUrl")))
        {
            services.AddSingleton<IAmazonSQS>(_ => new AmazonSQSClient(GetRegion(configuration)));
            services.AddHostedService<SqsEventConsumer>();
        }
        return services;
    }

    /// <summary>Adds one event handler (scoped, so it can use the DbContext).</summary>
    public static IServiceCollection AddHabitLoopEventHandler<THandler>(this IServiceCollection services)
        where THandler : class, IEventHandler
    {
        services.AddScoped<IEventHandler, THandler>();
        return services;
    }

    /// <summary>
    /// <c>POST /internal/events</c>: local event delivery from the event-router. Answers 200 when handled
    /// (or ignored), 500 when a handler failed so the router retries. Never routed by nginx/ALB.
    /// </summary>
    public static IEndpointRouteBuilder MapHabitLoopInternalEvents(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/internal/events", async (EventEnvelope envelope, EventDispatcher dispatcher, CancellationToken ct) =>
            {
                await dispatcher.DispatchAsync(envelope, ct);
                return Results.Ok(ApiResponse.Ok("Event handled."));
            })
            .AllowAnonymous()
            .WithTags("Internal")
            .WithSummary("Local event delivery from the event-router (AWS uses SQS instead).");
        return endpoints;
    }

    /// <summary>At most ~5 s in total: 2 s per try, 2 retries. Public so a test can check the numbers stay valid.</summary>
    public static void ConfigureLocalEventBusResilience(HttpStandardResilienceOptions options)
    {
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(5);
        options.Retry.MaxRetryAttempts = 2;
        options.Retry.Delay = TimeSpan.FromMilliseconds(200);
    }

    private static RegionEndpoint GetRegion(IConfiguration configuration) =>
        RegionEndpoint.GetBySystemName(configuration.GetValue<string>("AWS:Region") ?? "ap-south-1");
}

/// <summary>Builds envelopes with the current request's correlation ID, so services don't repeat that code.</summary>
public sealed class EventFactory(ICorrelationContext correlation)
{
    public EventEnvelope Create<TPayload>(string type, string source, TPayload payload, Guid? userId, Guid? communityId = null) =>
        EventEnvelope.Create(type, source, payload, userId, communityId, correlation.CorrelationId);
}
