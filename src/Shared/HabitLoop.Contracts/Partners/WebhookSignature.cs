using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace HabitLoop.Shared.Partners;

/// <summary>
/// HMAC-SHA256 webhook signatures (docs/contracts/events.md §6).
/// Signed string = <c>"&lt;unix timestamp&gt;.&lt;raw body bytes&gt;"</c>; header value = <c>sha256=&lt;lower-case hex&gt;</c>.
/// Used by the Integration Service (verify + the Simulate button) and the Mock Wearable tool (sign).
/// </summary>
public static class WebhookSignature
{
    public const string Prefix = "sha256=";

    /// <summary>Header carrying <c>sha256=&lt;hex&gt;</c>.</summary>
    public const string SignatureHeader = "X-HL-Signature";

    /// <summary>Header carrying the Unix-seconds timestamp that is part of the signed string.</summary>
    public const string TimestampHeader = "X-HL-Timestamp";

    /// <summary>How far the timestamp may be from "now" before the request is treated as a replay.</summary>
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromSeconds(300);

    public static string Compute(string secret, long unixTimestamp, ReadOnlySpan<byte> body)
    {
        var prefix = Encoding.UTF8.GetBytes(unixTimestamp.ToString(CultureInfo.InvariantCulture) + ".");
        var signed = new byte[prefix.Length + body.Length];
        prefix.CopyTo(signed, 0);
        body.CopyTo(signed.AsSpan(prefix.Length));

        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed);
        return Prefix + Convert.ToHexStringLower(hash);
    }

    /// <summary>
    /// Checks the timestamp window and the signature (constant-time compare).
    /// Returns false with a short reason (safe to log; never contains the secret).
    /// </summary>
    public static bool Verify(
        string secret,
        string? timestampHeader,
        string? signatureHeader,
        ReadOnlySpan<byte> body,
        DateTimeOffset now,
        out string reason)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            reason = "No webhook secret configured";
            return false;
        }

        if (!long.TryParse(timestampHeader, NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp))
        {
            reason = "Missing or invalid timestamp header";
            return false;
        }

        var sent = DateTimeOffset.FromUnixTimeSeconds(timestamp);
        if ((now - sent).Duration() > MaxClockSkew)
        {
            reason = "Timestamp outside the allowed window";
            return false;
        }

        if (string.IsNullOrWhiteSpace(signatureHeader) || !signatureHeader.StartsWith(Prefix, StringComparison.Ordinal))
        {
            reason = "Missing or malformed signature header";
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Compute(secret, timestamp, body));
        var actual = Encoding.ASCII.GetBytes(signatureHeader.Trim().ToLowerInvariant());
        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
        {
            reason = "Signature mismatch";
            return false;
        }

        reason = string.Empty;
        return true;
    }
}
