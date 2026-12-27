using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Hubs;

[Authorize]
public sealed class NotificationsHub(IUserLockCache userLockCache) : Hub
{
    public static string UserGroupName(Guid userId) => $"user:{userId:D}";

    public override async Task OnConnectedAsync()
    {
        var raw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? Context.User?.FindFirstValue("sub");

        if (Guid.TryParse(raw, out var userId))
        {
            if (await userLockCache.IsUserLockedAsync(userId, Context.ConnectionAborted))
            {
                Context.Abort();
                return;
            }

            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroupName(userId), Context.ConnectionAborted);
        }

        await base.OnConnectedAsync();
    }
}
