using System.Net;
using Hangfire.Dashboard;
using SmartFitness.Core.Enums;

namespace SmartFitness.Api.Middlewares;

public sealed class HangfireDashboardAuthorizationFilter(bool isDevelopment) : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();

        if (isDevelopment)
        {
            var remoteIp = httpContext.Connection.RemoteIpAddress;
            return remoteIp is null || IPAddress.IsLoopback(remoteIp);
        }

        return httpContext.User.Identity?.IsAuthenticated == true &&
               httpContext.User.IsInRole(nameof(UserRole.Admin));
    }
}
