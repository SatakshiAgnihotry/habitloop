using HabitLoop.RecommendationService.Clients;
using HabitLoop.RecommendationService.Data;
using HabitLoop.RecommendationService.Events;
using HabitLoop.RecommendationService.Services;
using HabitLoop.Shared.Hosting;
using HabitLoop.Shared.Http;
using HabitLoop.Shared.Messaging;
using HabitLoop.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

const string serviceName = "RecommendationService";

var builder = WebApplication.CreateBuilder(args);
builder.AddHabitLoopDefaults(serviceName);

builder.Services.AddDbContext<RecommendationDbContext>(options => options
    .UseNpgsql(builder.Configuration.GetConnectionString("Default"), npgsql => npgsql.EnableRetryOnFailure(3))
    .UseSnakeCaseNamingConvention());
builder.Services.AddHealthChecks().AddDbContextCheck<RecommendationDbContext>(tags: [HabitLoopServiceDefaults.ReadyTag]);

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddInternalServiceClient<IActivityDirectory, ActivityServiceClient>(builder.Configuration, "ActivityService");
builder.Services.AddInternalServiceClient<IUserDirectory, UserServiceClient>(builder.Configuration, "UserService");
builder.Services.AddInternalServiceClient<IChallengeDirectory, ChallengeServiceClient>(builder.Configuration, "ChallengeService");

builder.Services.AddHabitLoopEventBus(builder.Configuration);
builder.Services.AddHabitLoopEventConsumers(builder.Configuration);
builder.Services.AddHabitLoopEventHandler<RecommendationEventHandler>();

builder.Services.AddOptions<RecommendationWorkerOptions>().Bind(builder.Configuration.GetSection(RecommendationWorkerOptions.SectionName));
builder.Services.AddHostedService<RecommendationWorker>();
builder.Services.AddScoped<RecommendationsService>();

var app = builder.Build();
app.UseHabitLoopDefaults(serviceName);
app.MapHabitLoopInternalEvents();
await app.MigrateDatabaseAsync<RecommendationDbContext>();
await app.RunAsync();

/// <summary>Exposed so integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program;
