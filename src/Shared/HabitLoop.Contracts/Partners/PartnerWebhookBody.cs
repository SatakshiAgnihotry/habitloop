namespace HabitLoop.Shared.Partners;

/// <summary>
/// The Mock Wearable's webhook body (frozen in docs/contracts/events.md §6). It is deliberately NOT our format,
/// so the Partner Event Lambda has something to validate and normalize.
/// Everything is nullable/strings here: checking it is the normalizer's job, not the deserializer's.
/// </summary>
/// <param name="EventId">The partner's unique event ID, becomes <c>externalEventId</c>.</param>
/// <param name="PartnerUserId">The partner's user ID, matches <c>device_connections.external_user_id</c>.</param>
/// <param name="DeviceType">watch | band | phone | anything else.</param>
/// <param name="ActivityType">run | walk | ride | swim | workout.</param>
/// <param name="DistanceUnit">km | mi (required when <paramref name="Distance"/> is set).</param>
/// <param name="StartTime">ISO-8601 timestamp, e.g. "2026-11-20T01:30:00Z".</param>
public sealed record PartnerWebhookBody(
    string? EventId,
    string? PartnerUserId,
    string? DeviceType,
    string? ActivityType,
    decimal? Distance,
    string? DistanceUnit,
    int? DurationSec,
    int? Steps,
    string? StartTime,
    string? EndTime);

/// <summary>Known partners. Only the simulated one exists.</summary>
public static class PartnerProviders
{
    public const string MockWearable = "mock-wearable";

    /// <summary>Activity types the Mock Wearable sends (anything else is rejected by the normalizer).</summary>
    public static IReadOnlyList<string> MockWearableActivityTypes { get; } = ["run", "walk", "ride", "swim", "workout"];
}
