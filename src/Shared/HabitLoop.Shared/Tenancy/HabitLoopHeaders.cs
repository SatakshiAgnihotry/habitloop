namespace HabitLoop.Shared.Tenancy;

/// <summary>HTTP header names used across HabitLoop (frozen in docs/contracts/conventions.md).</summary>
public static class HabitLoopHeaders
{
    /// <summary>The active community (tenant). Required by Challenge-Service tenant endpoints.</summary>
    public const string CommunityId = "X-Community-Id";

    /// <summary>Traces one user action through all services, events and logs.</summary>
    public const string CorrelationId = "X-Correlation-Id";

    /// <summary>Partner webhook HMAC signature: <c>sha256=&lt;hex&gt;</c>.</summary>
    public const string WebhookSignature = Partners.WebhookSignature.SignatureHeader;

    /// <summary>Partner webhook timestamp (Unix seconds); part of the signed string.</summary>
    public const string WebhookTimestamp = Partners.WebhookSignature.TimestampHeader;
}

/// <summary>
/// Marks a controller or action that needs an active community (<c>X-Community-Id</c>).
/// The Challenge Service's tenant middleware enforces it; Swagger shows the header as required.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class RequiresCommunityAttribute : Attribute;
