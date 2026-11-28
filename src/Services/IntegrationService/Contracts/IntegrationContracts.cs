using System.ComponentModel.DataAnnotations;
using HabitLoop.IntegrationService.Domain;

namespace HabitLoop.IntegrationService.Contracts;

public sealed record ProviderDto(string Key, string Name, string Description, IReadOnlyList<string> ActivityTypes);

public sealed record ConnectRequest
{
    [Required, MaxLength(32)]
    public string Provider { get; init; } = string.Empty;
}

public sealed record ConnectionDto(
    Guid Id,
    string Provider,
    string ExternalUserId,
    ConnectionStatus Status,
    DateTimeOffset ConnectedAt,
    DateTimeOffset? DisconnectedAt,
    DateTimeOffset? LastEventAt);

/// <summary>
/// The "Simulate workout" button. All optional. Defaults: run, 5 km, 30 min, finished just now.
/// Any activityType is accepted here on purpose (e.g. "kayak"), so the rejected path can be demonstrated.
/// </summary>
public sealed record SimulateRequest
{
    [MaxLength(32)]
    public string? ActivityType { get; init; }

    [Range(0, 1000)]
    public decimal? Distance { get; init; }

    /// <summary>km | mi (default km)</summary>
    [MaxLength(8)]
    public string? DistanceUnit { get; init; }

    [Range(0, 1440)]
    public int? DurationMinutes { get; init; }

    [Range(0, 1_000_000)]
    public int? Steps { get; init; }

    /// <summary>Default: now minus the duration (the workout just ended).</summary>
    public DateTimeOffset? StartedAt { get; init; }
}

public sealed record RawEventDto(
    Guid Id,
    string Provider,
    string ExternalEventId,
    string? ActivityType,
    RawEventStatus Status,
    string? RejectionReason,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? ProcessedAt);

/// <summary>What the webhook answers the partner.</summary>
public sealed record WebhookAcceptedDto(Guid RawEventId);
