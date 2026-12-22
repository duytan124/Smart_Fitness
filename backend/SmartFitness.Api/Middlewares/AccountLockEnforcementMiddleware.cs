using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using SmartFitness.Core.Common;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Middlewares;

public sealed class AccountLockEnforcementMiddleware(RequestDelegate next)
{
    public const string LockedErrorCode = "ACCOUNT_LOCKED";
    public const string LockedErrorMessage =
        "Tài khoản của bạn đã bị khóa. Vui lòng liên hệ quầy lễ tân hoặc quản trị viên.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public async Task InvokeAsync(HttpContext context, IUserLockCache userLockCache)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var rawUserId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? context.User.FindFirstValue("sub");

            if (Guid.TryParse(rawUserId, out var userId))
            {
                var isLocked = await userLockCache.IsUserLockedAsync(userId, context.RequestAborted);
                if (isLocked)
                {
                    if (context.Response.HasStarted)
                    {
                        return;
                    }

                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/json; charset=utf-8";

                    var payload = new ApiErrorResponse(
                        LockedErrorCode,
                        LockedErrorMessage,
                        context.TraceIdentifier);

                    await context.Response.WriteAsync(
                        JsonSerializer.Serialize(payload, JsonOptions),
                        context.RequestAborted);
                    return;
                }
            }
        }

        await next(context);
    }
}
