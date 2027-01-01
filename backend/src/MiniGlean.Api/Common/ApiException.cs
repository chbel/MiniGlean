using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MiniGlean.Api.Common;

/// <summary>An expected failure whose message is safe and useful to show to the user.</summary>
public class ApiException(int status, string message) : Exception(message)
{
    public int Status => status;

    public static ApiException BadRequest(string message) => new(400, message);
    public static ApiException Unauthorized(string message) => new(401, message);
    public static ApiException Forbidden(string message) => new(403, message);
    public static ApiException NotFound(string what) => new(404, $"{what} not found.");
    public static ApiException Conflict(string message) => new(409, message);
}

public class ApiExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        if (exception is not ApiException api) return false;
        http.Response.StatusCode = api.Status;
        await http.Response.WriteAsJsonAsync(new ProblemDetails { Status = api.Status, Title = api.Message }, ct);
        return true;
    }
}
