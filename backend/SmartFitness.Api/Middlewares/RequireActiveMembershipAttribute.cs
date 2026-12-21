using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using SmartFitness.Core.Common;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Middlewares;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireActiveMembershipAttribute : Attribute, IAsyncActionFilter
{
    private const string MembershipInactiveCode = "MEMBERSHIP_INACTIVE";
    private const string MembershipInactiveMessage =
        "Gói hội viên của bạn chưa kích hoạt, đang bảo lưu hoặc đã hết hạn. Vui lòng gia hạn để tiếp tục sử dụng.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        var user = httpContext.User;

        if (user.Identity?.IsAuthenticated != true)
        {
            context.Result = CreateErrorResult(
                StatusCodes.Status401Unauthorized,
                "UNAUTHORIZED",
                "Vui lòng đăng nhập để tiếp tục.",
                httpContext.TraceIdentifier);
            return;
        }

        // Non-Member operational roles bypass membership gating (BR-36).
        if (user.IsInRole(nameof(UserRole.Admin)) ||
            user.IsInRole(nameof(UserRole.Staff)) ||
            user.IsInRole(nameof(UserRole.PT)))
        {
            await next();
            return;
        }

        if (user.IsInRole(nameof(UserRole.Member)))
        {
            var rawUserId = user.FindFirstValue(ClaimTypes.NameIdentifier)
                            ?? user.FindFirstValue("sub");

            if (!Guid.TryParse(rawUserId, out var memberId))
            {
                context.Result = CreateErrorResult(
                    StatusCodes.Status401Unauthorized,
                    "UNAUTHORIZED",
                    "Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.",
                    httpContext.TraceIdentifier);
                return;
            }

            var gateService = httpContext.RequestServices.GetRequiredService<ISubscriptionGateService>();
            var status = await gateService.GetMemberStatusAsync(memberId, httpContext.RequestAborted);

            if (status != SubscriptionStatus.Active)
            {
                context.Result = CreateErrorResult(
                    StatusCodes.Status403Forbidden,
                    MembershipInactiveCode,
                    MembershipInactiveMessage,
                    httpContext.TraceIdentifier);
                return;
            }
        }

        await next();
    }

    private static JsonResult CreateErrorResult(
        int statusCode,
        string code,
        string message,
        string traceId)
    {
        var payload = new ApiErrorResponse(code, message, traceId);
        return new JsonResult(payload, JsonOptions)
        {
            StatusCode = statusCode,
            ContentType = "application/json; charset=utf-8"
        };
    }
}
