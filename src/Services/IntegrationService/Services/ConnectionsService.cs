using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using HabitLoop.IntegrationService.Contracts;
using HabitLoop.IntegrationService.Data;
using HabitLoop.IntegrationService.Domain;
using HabitLoop.Shared.Errors;
using HabitLoop.Shared.Http;
using HabitLoop.Shared.Partners;
using HabitLoop.Shared.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.IntegrationService.Services;

/// <summary>Connect/disconnect partners, list raw events, and the "Simulate workout" button.</summary>
public sealed class ConnectionsService(
    IntegrationDbContext db,
    ProviderRegistry providers,
    IHttpClientFactory httpClients,
    TimeProvider clock,
    ILogger<ConnectionsService> logger)
{
    /// <summary>Named HttpClient that calls this same service's webhook (base URL = <c>Integration:SelfBaseUrl</c>).</summary>
    public const string SelfClientName = "integration-self";

    public IReadOnlyList<ProviderDto> ListProviders() =>
        providers.All.Select(p => new ProviderDto(p.Key, p.Name, p.Description, p.ActivityTypes)).ToList();

    public async Task<IReadOnlyList<ConnectionDto>> ListAsync(Guid userId, CancellationToken ct) =>
        await db.Connections.AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.ConnectedAt)
            .Select(c => ToDto(c))
            .ToListAsync(ct);

    public async Task<ConnectionDto> ConnectAsync(Guid userId, string providerKey, CancellationToken ct)
    {
        var provider = providers.Find(providerKey)
                       ?? throw new ValidationException("Validation failed.", [$"provider: unknown provider '{providerKey}'."]);

        if (await db.Connections.AnyAsync(c => c.UserId == userId && c.Provider == provider.Key && c.Status == ConnectionStatus.Connected, ct))
            throw new ConflictException($"You are already connected to {provider.Name}.");

        var connection = new DeviceConnection
        {
            UserId = userId,
            Provider = provider.Key,
            ExternalUserId = await NewExternalUserIdAsync(provider, ct),
            Status = ConnectionStatus.Connected,
            ConnectedAt = clock.GetUtcNow(),
        };
        db.Connections.Add(connection);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException($"You are already connected to {provider.Name}.");
        }

        logger.LogInformation("IntegrationConnected {ConnectionId} {Provider} for {UserId}", connection.Id, provider.Key, userId);
        return ToDto(connection);
    }

    public async Task<ConnectionDto> DisconnectAsync(Guid userId, Guid connectionId, CancellationToken ct)
    {
        var connection = await FindOwnAsync(userId, connectionId, ct);
        if (connection.Status == ConnectionStatus.Connected)
        {
            connection.Status = ConnectionStatus.Disconnected;
            connection.DisconnectedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            logger.LogInformation("IntegrationDisconnected {ConnectionId} for {UserId}", connectionId, userId);
        }
        return ToDto(connection);
    }

    public async Task<IReadOnlyList<RawEventDto>> ListEventsAsync(Guid userId, int limit, CancellationToken ct) =>
        await db.RawEvents.AsNoTracking()
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.ReceivedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .Select(r => ToDto(r))
            .ToListAsync(ct);

    /// <summary>
    /// Builds a Mock Wearable body, signs it with the webhook secret, and POSTs it to our own
    /// <c>/api/webhooks/mock-wearable</c>, exactly the path (and checks) a real partner would use.
    /// </summary>
    public async Task<RawEventDto> SimulateAsync(Guid userId, Guid connectionId, SimulateRequest request, CancellationToken ct)
    {
        var connection = await FindOwnAsync(userId, connectionId, ct);
        if (connection.Status != ConnectionStatus.Connected)
            throw new ValidationException("This connection is disconnected. Connect again to simulate a workout.");
        var provider = providers.Get(connection.Provider);

        var duration = request.DurationMinutes ?? 30;
        var startedAt = (request.StartedAt ?? clock.GetUtcNow().AddMinutes(-duration)).ToUniversalTime();
        var body = new PartnerWebhookBody(
            EventId: $"mw-evt-{Guid.NewGuid():N}"[..22],
            PartnerUserId: connection.ExternalUserId,
            DeviceType: "watch",
            ActivityType: string.IsNullOrWhiteSpace(request.ActivityType) ? "run" : request.ActivityType.Trim(),
            Distance: request.Distance ?? 5m,
            DistanceUnit: string.IsNullOrWhiteSpace(request.DistanceUnit) ? "km" : request.DistanceUnit.Trim(),
            DurationSec: duration * 60,
            Steps: request.Steps,
            StartTime: startedAt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            EndTime: startedAt.AddMinutes(duration).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));

        var bytes = PartnerBodyJson.Serialize(body);
        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds();
        using var message = new HttpRequestMessage(HttpMethod.Post, $"api/webhooks/{provider.Key}")
        {
            Content = new ByteArrayContent(bytes) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } },
        };
        message.Headers.Add(HabitLoopHeaders.WebhookTimestamp, timestamp.ToString(CultureInfo.InvariantCulture));
        message.Headers.Add(HabitLoopHeaders.WebhookSignature, WebhookSignature.Compute(providers.GetSecret(provider), timestamp, bytes));

        using var response = await httpClients.CreateClient(SelfClientName).SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Simulated webhook call failed with {(int)response.StatusCode}.");
        var accepted = await response.ReadDataAsync<WebhookAcceptedDto>(ct);

        logger.LogInformation("WorkoutSimulated {ExternalEventId} for {ConnectionId}", body.EventId, connectionId);
        return await db.RawEvents.AsNoTracking().Where(r => r.Id == accepted.RawEventId).Select(r => ToDto(r)).FirstAsync(ct);
    }

    private async Task<DeviceConnection> FindOwnAsync(Guid userId, Guid connectionId, CancellationToken ct) =>
        await db.Connections.FirstOrDefaultAsync(c => c.Id == connectionId && c.UserId == userId, ct)
        ?? throw new NotFoundException("Connection not found.");

    private async Task<string> NewExternalUserIdAsync(PartnerProvider provider, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var id = provider.ExternalUserIdPrefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(3));
            if (!await db.Connections.AnyAsync(c => c.Provider == provider.Key && c.ExternalUserId == id, ct))
                return id;
        }
        throw new InvalidOperationException("Could not generate a unique partner user ID.");
    }

    public static ConnectionDto ToDto(DeviceConnection c) =>
        new(c.Id, c.Provider, c.ExternalUserId, c.Status, c.ConnectedAt, c.DisconnectedAt, c.LastEventAt);

    public static RawEventDto ToDto(RawPartnerEvent r) =>
        new(r.Id, r.Provider, r.ExternalEventId, r.ActivityType, r.Status, r.RejectionReason, r.ReceivedAt, r.ProcessedAt);
}
