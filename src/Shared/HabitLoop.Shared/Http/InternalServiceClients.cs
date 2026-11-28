using System.Net;
using System.Net.Http.Json;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Json;
using HabitLoop.Shared.Middleware;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HabitLoop.Shared.Http;

/// <summary>
/// Typed HttpClients for calls to another HabitLoop service's <c>/internal/*</c> endpoints.
/// The base URL comes from config (e.g. <c>Services:UserService = http://user-service:8080</c>), which works both in
/// Docker (container DNS) and on ECS (Service Connect). Each client gets the correlation-ID header and Polly
/// (retry with backoff, circuit breaker, timeouts) through the standard resilience handler.
/// </summary>
public static class InternalServiceClients
{
    public static IServiceCollection AddInternalServiceClient<TClient, TImplementation>(
        this IServiceCollection services, IConfiguration configuration, string serviceKey)
        where TClient : class
        where TImplementation : class, TClient
    {
        var configKey = $"Services:{serviceKey}";
        services
            .AddHttpClient<TClient, TImplementation>(http =>
            {
                var url = configuration.GetValue<string>(configKey);
                if (string.IsNullOrWhiteSpace(url))
                    throw new InvalidOperationException($"Config '{configKey}' (env Services__{serviceKey}) must be set.");
                http.BaseAddress = new Uri(url.TrimEnd('/') + "/");
            })
            .AddHttpMessageHandler<CorrelationIdDelegatingHandler>()
            .AddStandardResilienceHandler();
        return services;
    }

    /// <summary>
    /// Reads <c>ApiResponse&lt;T&gt;.data</c>. Returns <c>default</c> for 404 (the internal APIs use 404 to mean
    /// "not a member" / "not found"); throws for any other failure.
    /// </summary>
    public static async Task<T?> ReadDataOrDefaultAsync<T>(this HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.NotFound)
            return default;

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<T>>(HabitLoopJson.Options, ct);
        return body is { Success: true } ? body.Data : default;
    }

    public static async Task<T> ReadDataAsync<T>(this HttpResponseMessage response, CancellationToken ct)
    {
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<T>>(HabitLoopJson.Options, ct);
        return body is { Success: true, Data: { } data }
            ? data
            : throw new HttpRequestException($"Internal call to {response.RequestMessage?.RequestUri} returned no data.");
    }
}
