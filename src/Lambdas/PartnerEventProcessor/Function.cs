using System.Text.Json;
using Amazon.EventBridge;
using Amazon.EventBridge.Model;
using Amazon.Lambda.Core;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Json;
using HabitLoop.Shared.Partners;

namespace HabitLoop.PartnerEventProcessor;

/// <summary>
/// Step 4 of the event flow (docs/contracts/events.md): EventBridge rule "partner.event.received" → this Lambda.
///   1. read our envelope from the EventBridge wrapper's <c>detail</c>
///   2. validate + enrich + normalize with <see cref="PartnerEventNormalizer"/> (same code as the local event-router)
///   3. PutEvents "partner.event.normalized" or "partner.event.rejected" on the same bus
/// A rejected partner event is a normal outcome, not an error. Only infrastructure problems throw, so EventBridge
/// retries them and finally sends them to the Lambda's DLQ.
/// Environment: <c>EVENT_BUS_NAME</c> (default <c>habitloop-bus</c>). AWS_REGION is set by Lambda itself.
/// </summary>
public sealed class Function
{
    private readonly IAmazonEventBridge _eventBridge;
    private readonly string _busName;
    private readonly TimeProvider _clock;

    /// <summary>Used by the Lambda runtime. Credentials come from the function's IAM role.</summary>
    public Function()
        : this(new AmazonEventBridgeClient(), Environment.GetEnvironmentVariable("EVENT_BUS_NAME") ?? "habitloop-bus", TimeProvider.System)
    {
    }

    public Function(IAmazonEventBridge eventBridge, string busName, TimeProvider clock)
    {
        _eventBridge = eventBridge;
        _busName = busName;
        _clock = clock;
    }

    public async Task HandleAsync(Stream input, ILambdaContext context)
    {
        using var reader = new StreamReader(input);
        var json = await reader.ReadToEndAsync();

        var received = EventBridgeMessage.ReadEnvelope(json);
        if (received.Type != EventTypes.PartnerEventReceived)
        {
            Log(context, "EventIgnored", received, $"unexpected type {received.Type}");
            return;
        }

        var result = PartnerEventNormalizer.Process(received, _clock.GetUtcNow());

        var response = await _eventBridge.PutEventsAsync(new PutEventsRequest
        {
            Entries =
            [
                new PutEventsRequestEntry
                {
                    EventBusName = _busName,
                    Source = result.Source,
                    DetailType = result.Type,
                    Detail = JsonSerializer.Serialize(result, HabitLoopJson.Options),
                    Time = result.OccurredAt.UtcDateTime,
                },
            ],
        });
        if (response.FailedEntryCount is > 0)
        {
            var entry = response.Entries?.FirstOrDefault(e => !string.IsNullOrEmpty(e.ErrorCode));
            throw new InvalidOperationException($"PutEvents failed: {entry?.ErrorCode} {entry?.ErrorMessage}");
        }

        var detail = result.Type == EventTypes.PartnerEventRejected
            ? result.GetPayload<PartnerEventRejectedPayload>().Reason
            : $"new event {result.EventId}";
        Log(context, result.Type == EventTypes.PartnerEventNormalized ? "PartnerEventNormalized" : "PartnerEventRejected", received, detail);
    }

    /// <summary>One JSON line per outcome, with the same field names as the services' logs (for CloudWatch queries).</summary>
    private static void Log(ILambdaContext context, string message, EventEnvelope envelope, string detail) =>
        context.Logger.LogInformation(JsonSerializer.Serialize(new
        {
            Message = message,
            Service = "PartnerEventProcessor",
            envelope.EventId,
            envelope.CorrelationId,
            Detail = detail,
        }));
}
