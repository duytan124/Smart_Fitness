using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using SmartFitness.Core.Common;

namespace SmartFitness.Api.Middlewares;

public sealed class VietnameseExceptionMiddleware(
    RequestDelegate next,
    ILogger<VietnameseExceptionMiddleware> logger)
{
    private const string InternalErrorCode = "INTERNAL_SERVER_ERROR";
    private const string InternalErrorMessage = "Đã xảy ra lỗi hệ thống. Vui lòng thử lại sau.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (DomainException ex)
        {
            logger.LogWarning(
                "Domain error {Code} ({StatusCode}) on {Method} {Path} [TraceId={TraceId}]",
                ex.Code,
                ex.StatusCode,
                context.Request.Method,
                context.Request.Path,
                context.TraceIdentifier);

            if (context.Response.HasStarted)
            {
                throw;
            }

            await WriteErrorAsync(context, ex.StatusCode, ex.Code, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Unhandled exception on {Method} {Path} [TraceId={TraceId}]",
                context.Request.Method,
                context.Request.Path,
                context.TraceIdentifier);

            if (context.Response.HasStarted)
            {
                throw;
            }

            await WriteErrorAsync(
                context,
                StatusCodes.Status500InternalServerError,
                InternalErrorCode,
                InternalErrorMessage);
        }
    }

    private static async Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        string code,
        string message)
    {
        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";

        var payload = new ApiErrorResponse(code, message, context.TraceIdentifier);
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
