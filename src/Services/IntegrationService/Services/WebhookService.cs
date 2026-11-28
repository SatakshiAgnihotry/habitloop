using System.Text;
using System.Text.Json;
using HabitLoop.IntegrationService.Data;
using HabitLoop.IntegrationService.Domain;
using HabitLoop.Shared.Errors;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Json;
using HabitLoop.Shared.Messaging;
using HabitLoop.Shared.Middleware;
using HabitLoop.Shared.Partners;
using Microsoft.EntityFrameworkCore;

namespace HabitLoop.IntegrationService.Services;

/// <summary>
/// Step 3 of the event flow: a partner POSTs a signed workout.
///   verify signature + timestamp → store the RAW body (status Received) → publish <c>partner.event.received</c>.
/// Checking the body's content is NOT done here; that is the Lambda/normalizer's job (it may reject it).
/// </summary>
public sealed class WebhookService(
    IntegrationDbContext db,
    ProviderRegistry providers,
    IEventBus events,
    ICorrelationContext correlation,
    TimeProvider clock,
    ILogger<WebhookService> logger)
{
    public const int MaxBodyBytes = 64 * 1024;

    /// <returns>The raw event ID, and whether it is a duplicate of an earlier delivery.</returns>
    public async Task<(Guid RawEventId, bool Duplicate)> ReceiveAsync(
        string providerKey, string? timestamp, string? signature, byte[] body, CancellationToken ct)
    {
        var provider = providers.Get(providerKey); // 404 unknown provider

        if (!WebhookSignature.Verify(providers.GetSecret(provider), timestamp, signature, body, clock.GetUtcNow(), out var reason))
        {
            logger.LogWarning("WebhookSignatureInvalid {Provider}: {Reason}", provider.Key, reason);
            throw new UnauthorizedException("Invalid webhook signature.");
        }

        var (externalEventId, partnerUserId, activityType, data) = ParseEnvelopeFields(body);

        var existing = await db.RawEvents.AsNoTracking()
            .Where(r => r.Provider == provider.Key && r.ExternalEventId == externalEventId)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(ct);
        if (existing is { } duplicateId)
        {
            logger.LogInformation("WebhookDuplicate {Provider} {ExternalEventId} → {RawEventId}", provider.Key, externalEventId, duplicateId);
            return (duplicateId, true);
        }

        var now = clock.GetUtcNow();
        var connection = await db.Connections.FirstOrDefaultAsync(c =>
            c.Provider == provider.Key && c.ExternalUserId == partnerUserId && c.Status == ConnectionStatus.Connected, ct);

        var raw = new RawPartnerEvent
        {
            Provider = provider.Key,
            ExternalEventId = externalEventId,
            ConnectionId = connection?.Id,
            UserId = connection?.UserId,
            ActivityType = activityType is { Length: <= 32 } ? activityType : activityType?[..32],
            Payload = Encoding.UTF8.GetString(body),
            Status = connection is null ? RawEventStatus.Rejected : RawEventStatus.Received,
            RejectionReason = connection is null ? "Unknown partner user" : null,
            CorrelationId = correlation.CorrelationId,
            ReceivedAt = now,
            ProcessedAt = connection is null ? now : null,
        };
        db.RawEvents.Add(raw);
        if (connection is not null)
            connection.LastEventAt = now;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            var winner = await db.RawEvents.AsNoTracking()
                .Where(r => r.Provider == provider.Key && r.ExternalEventId == externalEventId)
                .Select(r => r.Id).FirstAsync(ct);
            return (winner, true);
        }

        if (connection is null)
        {
            logger.LogWarning("WebhookRejected {Provider} {ExternalEventId}: unknown partner user {PartnerUserId}",
                provider.Key, externalEventId, partnerUserId);
            return (raw.Id, false);
        }

        logger.LogInformation("WebhookReceived {Provider} {ExternalEventId} → {RawEventId} for {UserId}",
            provider.Key, externalEventId, raw.Id, connection.UserId);

        await events.PublishAsync(EventEnvelope.Create(
            EventTypes.PartnerEventReceived,
            EventSources.Integration,
            new PartnerEventReceivedPayload(raw.Id, provider.Key, externalEventId, partnerUserId, connection.Id, data),
            connection.UserId,
            communityId: null,
            correlation.CorrelationId), ct);

        return (raw.Id, false);
    }

    /// <summary>Only the fields needed to store and route the event. 400 if the body isn't JSON or lacks them.</summary>
    private static (string EventId, string PartnerUserId, string? ActivityType, JsonElement Data) ParseEnvelopeFields(byte[] body)
    {
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(body);
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new ValidationException("The webhook body is not valid JSON.");
        }

        static string? Text(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;

        var eventId = Text(root, "eventId");
        var partnerUserId = Text(root, "partnerUserId");
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(eventId) || eventId.Length > 100)
            errors.Add("eventId: required, at most 100 characters.");
        if (string.IsNullOrWhiteSpace(partnerUserId) || partnerUserId.Length > 100)
            errors.Add("partnerUserId: required, at most 100 characters.");
        if (errors.Count > 0)
            throw new ValidationException("Validation failed.", errors);

        return (eventId!, partnerUserId!, Text(root, "activityType"), root);
    }
}

/// <summary>Serializes the partner body the same way for signing and sending (Simulate button).</summary>
public static class PartnerBodyJson
{
    public static byte[] Serialize(PartnerWebhookBody body) => JsonSerializer.SerializeToUtf8Bytes(body, HabitLoopJson.Options);
}
