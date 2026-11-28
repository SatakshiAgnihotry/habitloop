namespace HabitLoop.Shared.Api;

/// <summary>
/// The single response shape used by every HabitLoop API: <c>{ success, message, data, errors }</c>.
/// See docs/contracts/conventions.md.
/// </summary>
public sealed class ApiResponse<T>
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public T? Data { get; init; }
    public IReadOnlyList<string>? Errors { get; init; }

    public static ApiResponse<T> Ok(T data, string message = "OK") =>
        new() { Success = true, Message = message, Data = data };

    public static ApiResponse<T> Fail(string message, IEnumerable<string>? errors = null) =>
        new() { Success = false, Message = message, Errors = errors?.ToList() };
}

/// <summary>Non-generic helpers for responses that carry no data.</summary>
public static class ApiResponse
{
    public static ApiResponse<object?> Ok(string message = "OK") =>
        new() { Success = true, Message = message, Data = null };

    public static ApiResponse<object?> Fail(string message, IEnumerable<string>? errors = null) =>
        ApiResponse<object?>.Fail(message, errors);
}
