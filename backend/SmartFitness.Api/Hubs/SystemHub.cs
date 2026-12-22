using Microsoft.AspNetCore.SignalR;
using SmartFitness.Core.Common;

namespace SmartFitness.Api.Hubs;

public sealed record SystemPingResponse(string Message, string Timezone, string Timestamp);

public sealed class SystemHub : Hub
{
    public SystemPingResponse Ping()
    {
        return new SystemPingResponse(
            "pong",
            VietnamTime.TimeZoneId,
            VietnamTime.Now.ToString("O"));
    }
}
