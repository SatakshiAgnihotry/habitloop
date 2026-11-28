using System.Text;
using System.Text.Json;
using HabitLoop.Shared.Api;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace HabitLoop.Shared.Auth;

/// <summary>JWT settings, bound from the <c>Jwt</c> config section (env: <c>Jwt__Key</c>, ...).</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "habitloop";
    public string Audience { get; set; } = "habitloop";

    /// <summary>HMAC-SHA256 signing key, at least 32 characters. Comes from .env locally, Secrets Manager on AWS.</summary>
    public string Key { get; set; } = string.Empty;

    public int ExpiryMinutes { get; set; } = 1440;

    public SymmetricSecurityKey GetSigningKey()
    {
        if (string.IsNullOrWhiteSpace(Key) || Key.Length < 32)
            throw new InvalidOperationException("Jwt:Key must be set and at least 32 characters long.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key));
    }
}

/// <summary>Claim names inside HabitLoop tokens (frozen in docs/contracts/conventions.md).</summary>
public static class HabitLoopClaims
{
    public const string UserId = "sub";
    public const string Email = "email";
    public const string DisplayName = "name";
}

public static class JwtAuthExtensions
{
    /// <summary>
    /// Validates HabitLoop JWTs on every service. Only the User Service issues tokens;
    /// every service shares the same key, issuer and audience.
    /// 401/403 answers use the ApiResponse shape.
    /// </summary>
    public static IServiceCollection AddHabitLoopJwtAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.Key.Length >= 32, "Jwt:Key must be set and at least 32 characters long.")
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                options.MapInboundClaims = false; // keep "sub", "email", "name" as-is
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.GetSigningKey(),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = HabitLoopClaims.DisplayName,
                };
                options.Events = new JwtBearerEvents
                {
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        await WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized,
                            "Authentication is required. Send a valid 'Authorization: Bearer <token>' header.");
                    },
                    OnForbidden = context =>
                        WriteAsync(context.HttpContext, StatusCodes.Status403Forbidden,
                            "You do not have access to this resource."),
                };
            });

        services.AddAuthorization();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        return services;
    }

    private static Task WriteAsync(HttpContext context, int status, string message)
    {
        var json = context.RequestServices.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.WriteAsync(JsonSerializer.Serialize(ApiResponse.Fail(message), json.Value.SerializerOptions));
    }
}
