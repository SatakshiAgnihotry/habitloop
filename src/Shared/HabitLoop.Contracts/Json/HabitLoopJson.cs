using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HabitLoop.Shared.Json;

/// <summary>
/// JSON rules for all APIs and events: camelCase names, enums as strings,
/// <c>DateOnly</c> as "yyyy-MM-dd", <c>TimeOnly</c> as "HH:mm", timestamps as ISO-8601.
/// </summary>
public static class HabitLoopJson
{
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        options.PropertyNameCaseInsensitive = true;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        options.Converters.Add(new HourMinuteTimeOnlyConverter());
    }

    /// <summary>Shared options for code that serializes outside ASP.NET (events, HTTP clients).</summary>
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Configure(options);
        return options;
    }
}

/// <summary>Writes <see cref="TimeOnly"/> as "HH:mm". Reads "HH:mm" or "HH:mm:ss".</summary>
public sealed class HourMinuteTimeOnlyConverter : JsonConverter<TimeOnly>
{
    private static readonly string[] Formats = ["HH:mm", "HH:mm:ss"];

    public override TimeOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString();
        if (text is not null &&
            TimeOnly.TryParseExact(text, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return time;
        throw new JsonException($"'{text}' is not a valid time. Use HH:mm (24-hour), e.g. \"07:00\".");
    }

    public override void Write(Utf8JsonWriter writer, TimeOnly value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("HH:mm", CultureInfo.InvariantCulture));
}
