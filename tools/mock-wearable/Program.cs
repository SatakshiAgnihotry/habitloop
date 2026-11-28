using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HabitLoop.Shared.Json;
using HabitLoop.Shared.Partners;

var options = CliOptions.Parse(args);
if (options is null)
{
    CliOptions.PrintHelp();
    return 1;
}

var now = DateTimeOffset.UtcNow;
var startedAt = options.StartedAt ?? now.AddMinutes(-options.DurationMinutes);
var body = new PartnerWebhookBody(
    EventId: options.EventId ?? $"mw-evt-{Guid.NewGuid():N}"[..22],
    PartnerUserId: options.PartnerUserId,
    DeviceType: options.DeviceType,
    ActivityType: options.ActivityType,
    Distance: options.Distance,
    DistanceUnit: options.Distance is null ? null : options.DistanceUnit,
    DurationSec: options.DurationMinutes * 60,
    Steps: options.Steps,
    StartTime: startedAt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
    EndTime: startedAt.AddMinutes(options.DurationMinutes).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
var bytes = JsonSerializer.SerializeToUtf8Bytes(body, HabitLoopJson.Options);

using var http = new HttpClient { BaseAddress = new Uri(options.Url.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(30) };
var exitCode = 0;
for (var i = 1; i <= options.Times; i++)
{
    var timestamp = (options.OldTimestamp ? now.AddMinutes(-10) : DateTimeOffset.UtcNow).ToUnixTimeSeconds();
    var secret = options.BadSignature ? options.Secret + "-wrong" : options.Secret;

    using var request = new HttpRequestMessage(HttpMethod.Post, "api/webhooks/mock-wearable")
    {
        Content = new ByteArrayContent(bytes) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } },
    };
    request.Headers.Add(WebhookSignature.TimestampHeader, timestamp.ToString(CultureInfo.InvariantCulture));
    request.Headers.Add(WebhookSignature.SignatureHeader, WebhookSignature.Compute(secret, timestamp, bytes));

    Console.WriteLine($"--> POST {http.BaseAddress}api/webhooks/mock-wearable  (send {i}/{options.Times})");
    if (i == 1)
        Console.WriteLine(Encoding.UTF8.GetString(bytes));

    try
    {
        using var response = await http.SendAsync(request);
        Console.WriteLine($"<-- {(int)response.StatusCode} {response.StatusCode}");
        Console.WriteLine(await response.Content.ReadAsStringAsync());
        if (!response.IsSuccessStatusCode)
            exitCode = 2;
    }
    catch (HttpRequestException ex)
    {
        Console.Error.WriteLine($"Request failed: {ex.Message}");
        return 3;
    }
}
return exitCode;

internal sealed record CliOptions
{
    public string Url { get; init; } = Environment.GetEnvironmentVariable("MOCK_WEARABLE_URL") ?? "http://localhost:8080";
    public string Secret { get; init; } = Environment.GetEnvironmentVariable("WEBHOOK_SECRET") ?? string.Empty;
    public string PartnerUserId { get; init; } = string.Empty;
    public string ActivityType { get; init; } = "run";
    public string DeviceType { get; init; } = "watch";
    public decimal? Distance { get; init; } = 5m;
    public string DistanceUnit { get; init; } = "km";
    public int DurationMinutes { get; init; } = 30;
    public int? Steps { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public string? EventId { get; init; }
    public int Times { get; init; } = 1;
    public bool BadSignature { get; init; }
    public bool OldTimestamp { get; init; }

    public static CliOptions? Parse(string[] args)
    {
        var o = new CliOptions();
        for (var i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            try
            {
                o = args[i] switch
                {
                    "--url" => o with { Url = Next() },
                    "--secret" => o with { Secret = Next() },
                    "--partner-user" or "-u" => o with { PartnerUserId = Next() },
                    "--activity" or "-a" => o with { ActivityType = Next() },
                    "--device" => o with { DeviceType = Next() },
                    "--distance" or "-d" => o with { Distance = decimal.Parse(Next(), CultureInfo.InvariantCulture) },
                    "--no-distance" => o with { Distance = null },
                    "--unit" => o with { DistanceUnit = Next() },
                    "--minutes" or "-m" => o with { DurationMinutes = int.Parse(Next(), CultureInfo.InvariantCulture) },
                    "--steps" => o with { Steps = int.Parse(Next(), CultureInfo.InvariantCulture) },
                    "--start" => o with { StartedAt = DateTimeOffset.Parse(Next(), CultureInfo.InvariantCulture) },
                    "--event-id" => o with { EventId = Next() },
                    "--times" => o with { Times = Math.Max(1, int.Parse(Next(), CultureInfo.InvariantCulture)) },
                    "--bad-signature" => o with { BadSignature = true },
                    "--old-timestamp" => o with { OldTimestamp = true },
                    "--help" or "-h" => throw new ArgumentException(string.Empty),
                    _ => throw new ArgumentException($"Unknown option {args[i]}"),
                };
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException)
            {
                if (ex.Message.Length > 0)
                    Console.Error.WriteLine(ex.Message);
                return null;
            }
        }

        if (string.IsNullOrWhiteSpace(o.PartnerUserId))
        {
            Console.Error.WriteLine("--partner-user is required (the externalUserId shown by GET /api/integrations, e.g. mw-3f9a1c).");
            return null;
        }
        if (string.IsNullOrWhiteSpace(o.Secret))
        {
            Console.Error.WriteLine("Set WEBHOOK_SECRET (same value as in .env) or pass --secret.");
            return null;
        }
        return o;
    }

    public static void PrintHelp() => Console.WriteLine("""
        Mock Wearable: sends a signed workout webhook to HabitLoop.

        Usage: mock-wearable --partner-user <mw-xxxxxx> [options]

          --url <base>          HabitLoop base URL (env MOCK_WEARABLE_URL, default http://localhost:8080)
          --secret <s>          webhook secret (env WEBHOOK_SECRET)
          -u, --partner-user    externalUserId of your connection (GET /api/integrations)
          -a, --activity <t>    run | walk | ride | swim | workout (anything else is rejected; try "kayak")
          -d, --distance <n>    distance (default 5); --no-distance to leave it out
          --unit <km|mi>        distance unit (default km)
          -m, --minutes <n>     duration in minutes (default 30)
          --steps <n>           step count
          --start <iso>         start time (default: now minus the duration)
          --device <t>          watch | band | phone | other (default watch)
          --event-id <id>       partner event ID (default: random). Reuse one to test duplicates.
          --times <n>           send the same event n times (duplicate test: the 2nd answer is 200, not 202)
          --bad-signature       sign with a wrong secret (expect 401)
          --old-timestamp       use a timestamp 10 minutes old (expect 401)
        """);
}
