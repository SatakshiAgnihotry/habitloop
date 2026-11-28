using HabitLoop.EventRouter.Routing;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Hosting;

const string serviceName = "EventRouter";

var builder = WebApplication.CreateBuilder(args);
builder.AddHabitLoopDefaults(serviceName);

builder.Services.AddOptions<RouterOptions>().Bind(builder.Configuration.GetSection(RouterOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RouterQueue>();
builder.Services.AddHostedService<RouterWorker>();
builder.Services.AddHttpClient(RouterWorker.DeliveryClientName, http => http.Timeout = TimeSpan.FromSeconds(10));

var app = builder.Build();
app.UseHabitLoopDefaults(serviceName);

app.MapPost("/events", (EventEnvelope envelope, RouterQueue queue, ILogger<Program> logger) =>
    {
        if (string.IsNullOrWhiteSpace(envelope.Type) || string.IsNullOrWhiteSpace(envelope.Source))
            return Results.BadRequest(ApiResponse.Fail("Validation failed.", ["type and source are required."]));

        queue.Enqueue(envelope);
        logger.LogInformation("EventAccepted {EventType} {EventId} from {Source}", envelope.Type, envelope.EventId, envelope.Source);
        return Results.Accepted(value: ApiResponse.Ok("Event accepted."));
    })
    .AllowAnonymous()
    .WithSummary("Publish an event (what LocalEventBus calls).");

app.MapGet("/routes", (RouterQueue queue, Microsoft.Extensions.Options.IOptions<RouterOptions> options) =>
        Results.Ok(ApiResponse<object>.Ok(new
        {
            routes = EventRoutes.Table,
            targets = options.Value.Targets,
            pending = queue.Pending,
        })))
    .AllowAnonymous()
    .WithSummary("Show the routing table, the configured targets and how many events are in flight.");

await app.RunAsync();

/// <summary>Exposed so tests can start the router with WebApplicationFactory.</summary>
public partial class Program;
