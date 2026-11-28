using HabitLoop.Shared.Hosting;
using HabitLoop.Shared.Persistence;
using HabitLoop.UserService.Data;
using HabitLoop.UserService.Services;
using Microsoft.EntityFrameworkCore;

const string serviceName = "UserService";

var builder = WebApplication.CreateBuilder(args);
builder.AddHabitLoopDefaults(serviceName);

builder.Services.AddDbContext<UsersDbContext>(options => options
    .UseNpgsql(builder.Configuration.GetConnectionString("Default"), npgsql => npgsql.EnableRetryOnFailure(3))
    .UseSnakeCaseNamingConvention());
builder.Services.AddHealthChecks().AddDbContextCheck<UsersDbContext>(tags: [HabitLoopServiceDefaults.ReadyTag]);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IUserAccountService, UserAccountService>();

var app = builder.Build();
app.UseHabitLoopDefaults(serviceName);
await app.MigrateDatabaseAsync<UsersDbContext>();
await app.RunAsync();

/// <summary>Exposed so integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program;
