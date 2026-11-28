using HabitLoop.IntegrationService.Data;
using HabitLoop.IntegrationService.Events;
using HabitLoop.IntegrationService.Services;
using HabitLoop.Shared.Hosting;
using HabitLoop.Shared.Messaging;
using HabitLoop.Shared.Middleware;
using HabitLoop.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

const string serviceName = "IntegrationService";

var builder = WebApplication.CreateBuilder(args);
builder.AddHabitLoopDefaults(serviceName);

builder.Services.AddDbContext<IntegrationDbContext>(options => options
    .UseNpgsql(builder.Configuration.GetConnectionString("Default"), npgsql => npgsql.EnableRetryOnFailure(3))
    .UseSnakeCaseNamingConvention());
builder.Services.AddHealthChecks().AddDbContextCheck<IntegrationDbContext>(tags: [HabitLoopServiceDefaults.ReadyTag]);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ProviderRegistry>();
builder.Services.AddScoped<ConnectionsService>();
builder.Services.AddScoped<WebhookService>();

builder.Services.AddOptions<WebhookSecretCheck>()
    .Configure<IConfiguration>((check, config) => check.Secret = config.GetValue<string>("Webhooks:MockWearable:Secret"))
    .Validate(check => !string.IsNullOrWhiteSpace(check.Secret),
        "Webhooks:MockWearable:Secret (env Webhooks__MockWearable__Secret, from WEBHOOK_SECRET) must be set.")
    .ValidateOnStart();

builder.Services.AddHttpClient(ConnectionsService.SelfClientName, (sp, http) =>
    {
        var url = sp.GetRequiredService<IConfiguration>().GetValue<string>("Integration:SelfBaseUrl") ?? "http://localhost:8080";
        http.BaseAddress = new Uri(url.TrimEnd('/') + "/");
        http.Timeout = TimeSpan.FromSeconds(15);
    })
    .AddHttpMessageHandler<CorrelationIdDelegatingHandler>();

builder.Services.AddHabitLoopEventBus(builder.Configuration);
builder.Services.AddHabitLoopEventConsumers(builder.Configuration);
builder.Services.AddHabitLoopEventHandler<RawEventStatusHandler>();

var app = builder.Build();
app.UseHabitLoopDefaults(serviceName);
app.MapHabitLoopInternalEvents();
await app.MigrateDatabaseAsync<IntegrationDbContext>();
await app.RunAsync();

/// <summary>Exposed so integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program;

internal sealed class WebhookSecretCheck
{
    public string? Secret { get; set; }
}
