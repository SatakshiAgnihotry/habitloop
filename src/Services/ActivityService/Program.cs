using HabitLoop.ActivityService.Clients;
using HabitLoop.ActivityService.Data;
using HabitLoop.ActivityService.Events;
using HabitLoop.ActivityService.Services;
using HabitLoop.Shared.Hosting;
using HabitLoop.Shared.Http;
using HabitLoop.Shared.Messaging;
using HabitLoop.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

const string serviceName = "ActivityService";

var builder = WebApplication.CreateBuilder(args);
builder.AddHabitLoopDefaults(serviceName);

builder.Services.AddDbContext<ActivityDbContext>(options => options
    .UseNpgsql(builder.Configuration.GetConnectionString("Default"), npgsql => npgsql.EnableRetryOnFailure(3))
    .UseSnakeCaseNamingConvention());
builder.Services.AddHealthChecks().AddDbContextCheck<ActivityDbContext>(tags: [HabitLoopServiceDefaults.ReadyTag]);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();

builder.Services.AddInternalServiceClient<IUserDirectory, UserServiceClient>(builder.Configuration, "UserService");
builder.Services.AddInternalServiceClient<IChallengeDirectory, ChallengeServiceClient>(builder.Configuration, "ChallengeService");

builder.Services.AddHabitLoopEventBus(builder.Configuration);
builder.Services.AddHabitLoopEventConsumers(builder.Configuration);
builder.Services.AddHabitLoopEventHandler<WearableActivityHandler>();

builder.Services.AddScoped<HabitsService>();
builder.Services.AddScoped<LogsService>();

var app = builder.Build();
app.UseHabitLoopDefaults(serviceName);
app.MapHabitLoopInternalEvents();
await app.MigrateDatabaseAsync<ActivityDbContext>();
await app.RunAsync();

/// <summary>Exposed so integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program;
