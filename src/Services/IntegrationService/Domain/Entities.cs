namespace HabitLoop.IntegrationService.Domain;

public enum ConnectionStatus
{
    Connected,
    Disconnected,
}

/// <summary>A user's link to a partner (the Mock Wearable). Reconnecting after a disconnect creates a new row.</summary>
public sealed class DeviceConnection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public required string Provider { get; set; }

    /// <summary>The partner's ID for this user (generated on connect, e.g. "mw-3f9a1c"). Webhooks refer to it.</summary>
    public required string ExternalUserId { get; set; }

    public ConnectionStatus Status { get; set; }
    public DateTimeOffset ConnectedAt { get; set; }
    public DateTimeOffset? DisconnectedAt { get; set; }
    public DateTimeOffset? LastEventAt { get; set; }
}

public enum RawEventStatus
{
    /// <summary>Stored and published; waiting for the Lambda / normalizer.</summary>
    Received,

    /// <summary>The normalizer accepted it (partner.event.normalized).</summary>
    Processed,

    /// <summary>Unknown partner user, or the normalizer rejected it (partner.event.rejected).</summary>
    Rejected,
}

/// <summary>A partner webhook body exactly as received, plus its processing status (shown on the Integrations page).</summary>
public sealed class RawPartnerEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Provider { get; set; }
    public required string ExternalEventId { get; set; }
    public Guid? ConnectionId { get; set; }
    public Guid? UserId { get; set; }
    public string? ActivityType { get; set; }

    /// <summary>The raw JSON body (jsonb).</summary>
    public required string Payload { get; set; }

    public RawEventStatus Status { get; set; }
    public string? RejectionReason { get; set; }
    public string? CorrelationId { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
}

/// <summary>A partner HabitLoop can connect to. Only the simulated Mock Wearable exists.</summary>
/// <param name="ConfigSection">Section under <c>Webhooks</c> holding the signing secret, e.g. <c>Webhooks:MockWearable:Secret</c>.</param>
public sealed record PartnerProvider(
    string Key,
    string Name,
    string Description,
    IReadOnlyList<string> ActivityTypes,
    string ExternalUserIdPrefix,
    string ConfigSection);
