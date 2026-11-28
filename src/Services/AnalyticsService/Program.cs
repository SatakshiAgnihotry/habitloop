using Amazon;
using Amazon.DynamoDBv2;
using Amazon.Runtime;
using HabitLoop.AnalyticsService.Clients;
using HabitLoop.AnalyticsService.Events;
using HabitLoop.AnalyticsService.Services;
using HabitLoop.AnalyticsService.Storage;
using HabitLoop.Shared.Hosting;
using HabitLoop.Shared.Http;
using HabitLoop.Shared.Messaging;
using Microsoft.Extensions.Options;

const string serviceName = "AnalyticsService";

var builder = WebApplication.CreateBuilder(args);
builder.AddHabitLoopDefaults(serviceName);

builder.Services.AddOptions<DynamoDbOptions>().Bind(builder.Configuration.GetSection(DynamoDbOptions.SectionName));
var dynamoMode = builder.Configuration.GetValue<string>($"{DynamoDbOptions.SectionName}:Mode") ?? "DynamoDb";
if (dynamoMode.Equals("InMemory", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IAnalyticsStore, InMemoryAnalyticsStore>();
}
else
{
    builder.Services.AddSingleton<IAmazonDynamoDB>(sp =>
    {
        var options = sp.GetRequiredService<IOptions<DynamoDbOptions>>().Value;
        var region = RegionEndpoint.GetBySystemName(builder.Configuration.GetValue<string>("AWS:Region") ?? "ap-south-1");
        if (string.IsNullOrWhiteSpace(options.ServiceUrl))
            return new AmazonDynamoDBClient(region);   // AWS: credentials from the ECS task role
        return new AmazonDynamoDBClient(new BasicAWSCredentials("local", "local"),
            new AmazonDynamoDBConfig { ServiceURL = options.ServiceUrl, AuthenticationRegion = region.SystemName });
    });
    builder.Services.AddSingleton<IAnalyticsStore, DynamoDbAnalyticsStore>();
}
builder.Services.AddHealthChecks().AddCheck<AnalyticsStoreHealthCheck>("dynamodb", tags: [HabitLoopServiceDefaults.ReadyTag]);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();

builder.Services.AddInternalServiceClient<IUserDirectory, UserServiceClient>(builder.Configuration, "UserService");
builder.Services.AddInternalServiceClient<ICommunityDirectory, ChallengeServiceClient>(builder.Configuration, "ChallengeService");

builder.Services.AddHabitLoopEventConsumers(builder.Configuration);
builder.Services.AddHabitLoopEventHandler<AnalyticsEventHandler>();

builder.Services.AddScoped<AnalyticsQueries>();

var app = builder.Build();
app.UseHabitLoopDefaults(serviceName);
app.MapHabitLoopInternalEvents();
await app.EnsureTableAsync();
await app.RunAsync();

/// <summary>Exposed so integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program;
