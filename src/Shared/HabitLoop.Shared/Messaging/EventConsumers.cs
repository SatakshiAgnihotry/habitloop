using Amazon.SQS;
using Amazon.SQS.Model;
using HabitLoop.Shared.Events;
using HabitLoop.Shared.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog.Context;

namespace HabitLoop.Shared.Messaging;

/// <summary>
/// Finds the <see cref="IEventHandler"/>s for an event type and runs them.
/// Called by <c>POST /internal/events</c> (local) and by <see cref="SqsEventConsumer"/> (AWS),
/// so a handler doesn't know or care how the event arrived.
/// </summary>
public sealed class EventDispatcher(IEnumerable<IEventHandler> handlers, ILogger<EventDispatcher> logger)
{
    /// <summary>Runs every matching handler. Throws if one fails, so the sender retries (router / SQS redelivery).</summary>
    public async Task DispatchAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        using var logScope = LogContext.PushProperty("CorrelationId", envelope.CorrelationId);
        using var correlationScope = CorrelationScope.Begin(envelope.CorrelationId);

        var matching = handlers.Where(h => h.EventTypes.Contains(envelope.Type)).ToList();
        if (matching.Count == 0)
        {
            logger.LogInformation("EventIgnored {EventType} {EventId}: no handler in this service", envelope.Type, envelope.EventId);
            return;
        }

        foreach (var handler in matching)
        {
            try
            {
                await handler.HandleAsync(envelope, cancellationToken);
                logger.LogInformation("EventHandled {EventType} {EventId} by {Handler}",
                    envelope.Type, envelope.EventId, handler.GetType().Name);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "EventFailed {EventType} {EventId} in {Handler}",
                    envelope.Type, envelope.EventId, handler.GetType().Name);
                throw;
            }
        }
    }
}

/// <summary>Settings from the <c>Sqs</c> config section. The consumer only runs when <see cref="QueueUrl"/> is set (AWS).</summary>
public sealed class SqsOptions
{
    public const string SectionName = "Sqs";

    public string QueueUrl { get; set; } = string.Empty;

    /// <summary>Messages per receive call (1–10).</summary>
    public int MaxMessages { get; set; } = 10;

    /// <summary>Long-poll wait (0–20 s). Long polling keeps SQS request costs low.</summary>
    public int WaitTimeSeconds { get; set; } = 20;
}

/// <summary>
/// AWS only: long-polls this service's SQS queue, unwraps the EventBridge message, dispatches it, and deletes it
/// after success. On failure the message is left in the queue; SQS redelivers it, and after 5 tries
/// (maxReceiveCount) it moves to the DLQ.
/// </summary>
public sealed class SqsEventConsumer(
    IAmazonSQS sqs,
    IServiceScopeFactory scopes,
    IOptions<SqsOptions> options,
    ILogger<SqsEventConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        logger.LogInformation("SqsConsumerStarted for {QueueUrl}", settings.QueueUrl);

        while (!stoppingToken.IsCancellationRequested)
        {
            ReceiveMessageResponse response;
            try
            {
                response = await sqs.ReceiveMessageAsync(new ReceiveMessageRequest
                {
                    QueueUrl = settings.QueueUrl,
                    MaxNumberOfMessages = Math.Clamp(settings.MaxMessages, 1, 10),
                    WaitTimeSeconds = Math.Clamp(settings.WaitTimeSeconds, 0, 20),
                }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "SqsReceiveFailed for {QueueUrl}", settings.QueueUrl);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                continue;
            }

            foreach (var message in response.Messages ?? [])
                await ProcessAsync(settings.QueueUrl, message, stoppingToken);
        }
    }

    private async Task ProcessAsync(string queueUrl, Message message, CancellationToken ct)
    {
        try
        {
            var envelope = EventBridgeMessage.ReadEnvelope(message.Body);
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<EventDispatcher>().DispatchAsync(envelope, ct);
            await sqs.DeleteMessageAsync(queueUrl, message.ReceiptHandle, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "EventFailed SQS message {MessageId} will be retried by SQS", message.MessageId);
        }
    }
}
