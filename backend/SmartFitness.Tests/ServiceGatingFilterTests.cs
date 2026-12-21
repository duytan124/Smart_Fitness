using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using Xunit;

namespace SmartFitness.Tests;

public class ServiceGatingFilterTests
{
    private sealed class StubSubscriptionGateService(SubscriptionStatus status) : ISubscriptionGateService
    {
        public Task<SubscriptionStatus> GetMemberStatusAsync(Guid memberId, CancellationToken ct = default)
        {
            return Task.FromResult(status);
        }
    }

    private static ActionExecutingContext CreateContext(
        ClaimsPrincipal user,
        SubscriptionStatus memberStatus)
    {
        var services = new ServiceCollection()
            .AddSingleton<ISubscriptionGateService>(new StubSubscriptionGateService(memberStatus))
            .BuildServiceProvider();

        var httpContext = new DefaultHttpContext
        {
            User = user,
            RequestServices = services,
            TraceIdentifier = "trace-test-123"
        };

        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ActionDescriptor());

        return new ActionExecutingContext(
            actionContext,
            [],
            new Dictionary<string, object?>(),
            controller: new object());
    }

    private static ClaimsPrincipal CreatePrincipal(string role, Guid? userId = null, bool authenticated = true)
    {
        if (!authenticated)
        {
            return new ClaimsPrincipal(new ClaimsIdentity());
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.Role, role),
            new(ClaimTypes.NameIdentifier, (userId ?? Guid.NewGuid()).ToString())
        };

        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"));
    }

    [Fact]
    public async Task OnActionExecutionAsync_UnauthenticatedUser_Returns401VietnameseError()
    {
        var filter = new RequireActiveMembershipAttribute();
        var context = CreateContext(CreatePrincipal("Member", authenticated: false), SubscriptionStatus.Active);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, [], new object()));
        });

        Assert.False(nextCalled);
        var result = Assert.IsType<JsonResult>(context.Result);
        Assert.Equal(StatusCodes.Status401Unauthorized, result.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(result.Value);
        Assert.Equal("UNAUTHORIZED", error.Code);
        Assert.Equal("trace-test-123", error.TraceId);
    }

    [Theory]
    [InlineData(SubscriptionStatus.None)]
    [InlineData(SubscriptionStatus.Frozen)]
    [InlineData(SubscriptionStatus.Expired)]
    public async Task OnActionExecutionAsync_MemberWithInactiveSubscription_Returns403VietnameseError(
        SubscriptionStatus status)
    {
        var filter = new RequireActiveMembershipAttribute();
        var context = CreateContext(CreatePrincipal(nameof(UserRole.Member)), status);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, [], new object()));
        });

        Assert.False(nextCalled);
        var result = Assert.IsType<JsonResult>(context.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, result.StatusCode);

        var error = Assert.IsType<ApiErrorResponse>(result.Value);
        Assert.Equal("MEMBERSHIP_INACTIVE", error.Code);
        Assert.Equal(
            "Gói hội viên của bạn chưa kích hoạt, đang bảo lưu hoặc đã hết hạn. Vui lòng gia hạn để tiếp tục sử dụng.",
            error.Message);
        Assert.Equal("trace-test-123", error.TraceId);
    }

    [Fact]
    public async Task OnActionExecutionAsync_MemberWithActiveSubscription_AllowsRequest()
    {
        var filter = new RequireActiveMembershipAttribute();
        var context = CreateContext(CreatePrincipal(nameof(UserRole.Member)), SubscriptionStatus.Active);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, [], new object()));
        });

        Assert.True(nextCalled);
        Assert.Null(context.Result);
    }

    [Theory]
    [InlineData(nameof(UserRole.Admin))]
    [InlineData(nameof(UserRole.Staff))]
    [InlineData(nameof(UserRole.PT))]
    public async Task OnActionExecutionAsync_NonMemberRoles_BypassGatingEvenWhenStatusNone(string role)
    {
        var filter = new RequireActiveMembershipAttribute();
        var context = CreateContext(CreatePrincipal(role), SubscriptionStatus.None);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, [], new object()));
        });

        Assert.True(nextCalled);
        Assert.Null(context.Result);
    }
}
