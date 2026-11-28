using HabitLoop.IntegrationService.Contracts;
using HabitLoop.IntegrationService.Services;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Auth;
using HabitLoop.Shared.Errors;
using HabitLoop.Shared.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HabitLoop.IntegrationService.Controllers;

/// <summary>My partner connections and their events.</summary>
[ApiController]
[Route("api/integrations")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
public sealed class IntegrationsController(ConnectionsService connections, ICurrentUser user) : ControllerBase
{
    /// <summary>Partners that can be connected (just the Mock Wearable).</summary>
    [HttpGet("providers")]
    public ActionResult<ApiResponse<IReadOnlyList<ProviderDto>>> Providers() =>
        ApiResponse<IReadOnlyList<ProviderDto>>.Ok(connections.ListProviders());

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConnectionDto>>>> List(CancellationToken ct) =>
        ApiResponse<IReadOnlyList<ConnectionDto>>.Ok(await connections.ListAsync(user.UserId, ct));

    [HttpPost("connect")]
    [ProducesResponseType<ApiResponse<ConnectionDto>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Connect(ConnectRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created,
            ApiResponse<ConnectionDto>.Ok(await connections.ConnectAsync(user.UserId, request.Provider, ct), "Connected."));

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult<ApiResponse<ConnectionDto>>> Disconnect(Guid id, CancellationToken ct) =>
        ApiResponse<ConnectionDto>.Ok(await connections.DisconnectAsync(user.UserId, id, ct), "Disconnected.");

    /// <summary>My recent raw partner events, newest first, with their status.</summary>
    [HttpGet("events")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RawEventDto>>>> Events([FromQuery] int limit = 20, CancellationToken ct = default) =>
        ApiResponse<IReadOnlyList<RawEventDto>>.Ok(await connections.ListEventsAsync(user.UserId, limit, ct));

    /// <summary>"Simulate workout": sends a signed sample event through the real webhook. 202: processing continues asynchronously.</summary>
    [HttpPost("{id:guid}/simulate")]
    [ProducesResponseType<ApiResponse<RawEventDto>>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Simulate(Guid id, [FromBody] SimulateRequest? request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status202Accepted, ApiResponse<RawEventDto>.Ok(
            await connections.SimulateAsync(user.UserId, id, request ?? new SimulateRequest(), ct), "Workout sent."));
}

/// <summary>
/// Partner webhooks. No JWT: the partner proves itself with an HMAC signature over the raw body
/// (headers X-HL-Timestamp and X-HL-Signature; see docs/contracts/events.md §6).
/// </summary>
[ApiController]
[Route("api/webhooks")]
[AllowAnonymous]
[Tags("Webhooks")]
[Produces("application/json")]
public sealed class WebhooksController(WebhookService webhooks) : ControllerBase
{
    [HttpPost("{provider}")]
    [Consumes("application/json")]
    [ProducesResponseType<ApiResponse<WebhookAcceptedDto>>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ApiResponse<WebhookAcceptedDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Receive(
        string provider,
        [FromHeader(Name = HabitLoopHeaders.WebhookTimestamp)] string? timestamp,
        [FromHeader(Name = HabitLoopHeaders.WebhookSignature)] string? signature,
        CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);
        if (buffer.Length > WebhookService.MaxBodyBytes)
            throw new ValidationException($"The webhook body is larger than {WebhookService.MaxBodyBytes} bytes.");

        var (rawEventId, duplicate) = await webhooks.ReceiveAsync(provider, timestamp, signature, buffer.ToArray(), ct);
        var body = ApiResponse<WebhookAcceptedDto>.Ok(new WebhookAcceptedDto(rawEventId), duplicate ? "Duplicate event." : "Accepted.");
        return duplicate ? Ok(body) : StatusCode(StatusCodes.Status202Accepted, body);
    }
}
