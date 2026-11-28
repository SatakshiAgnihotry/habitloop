using System.Net;
using System.Text.Json;
using HabitLoop.Shared.Api;
using HabitLoop.Shared.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HabitLoop.Shared.Middleware;

/// <summary>
/// Catches exceptions and always answers with an <see cref="ApiResponse{T}"/>.
/// Known <see cref="AppException"/>s keep their status code; anything else is a 500
/// whose details are logged but not sent to the client.
/// </summary>
public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger,
    IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> jsonOptions)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (AppException ex) when (!context.Response.HasStarted)
        {
            if ((int)ex.StatusCode >= 500)
                logger.LogError(ex, "Request failed: {Message}", ex.Message);
            else
                logger.LogWarning("Request rejected with {StatusCode}: {Message}", (int)ex.StatusCode, ex.Message);

            await WriteAsync(context, ex.StatusCode, ApiResponse.Fail(ex.Message, ex.Errors));
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            logger.LogError(ex, "Unhandled exception");
            await WriteAsync(context, HttpStatusCode.InternalServerError,
                ApiResponse.Fail("An unexpected error occurred."));
        }
    }

    private Task WriteAsync(HttpContext context, HttpStatusCode status, ApiResponse<object?> body)
    {
        context.Response.Clear();
        context.Response.StatusCode = (int)status;
        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.WriteAsync(JsonSerializer.Serialize(body, jsonOptions.Value.SerializerOptions));
    }
}
