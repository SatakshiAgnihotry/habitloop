using HabitLoop.ChallengeService.Data;
using HabitLoop.ChallengeService.Services;
using HabitLoop.ChallengeService.Tenancy;
using HabitLoop.Shared.Hosting;
using HabitLoop.Shared.Messaging;
using HabitLoop.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

const string serviceName = "ChallengeService";

var builder = WebApplication.CreateBuilder(args);
builder.AddHabitLoopDefaults(serviceName);

builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddDbContext<ChallengeDbContext>(options => options
    .UseNpgsql(builder.Configuration.GetConnectionString("Default"), npgsql => npgsql.EnableRetryOnFailure(3))
    .UseSnakeCaseNamingConvention());
builder.Services.AddHealthChecks().AddDbContextCheck<ChallengeDbContext>(tags: [HabitLoopServiceDefaults.ReadyTag]);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHabitLoopEventBus(builder.Configuration); // publishes challenge.joined
builder.Services.AddScoped<CommunitiesService>();
builder.Services.AddScoped<ChallengesService>();

var app = builder.Build();
app.UseHabitLoopDefaults(serviceName);
app.UseMiddleware<TenantMiddleware>();
await app.MigrateDatabaseAsync<ChallengeDbContext>();
await app.RunAsync();

/// <summary>Exposed so integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program;
