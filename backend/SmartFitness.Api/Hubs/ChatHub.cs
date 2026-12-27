using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Chat;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Hubs;

[Authorize]
public sealed class ChatHub(
    IDirectChatService directChatService,
    IUserLockCache userLockCache) : Hub
{
    public static string GroupName(Guid threadId) => $"thread:{threadId:D}";

    public override async Task OnConnectedAsync()
    {
        var userId = GetCurrentUserId();
        if (await userLockCache.IsUserLockedAsync(userId, Context.ConnectionAborted))
        {
            Context.Abort();
            return;
        }

        await base.OnConnectedAsync();
    }

    public async Task JoinThread(Guid threadId)
    {
        var userId = GetCurrentUserId();
        if (await userLockCache.IsUserLockedAsync(userId, Context.ConnectionAborted))
        {
            throw new HubException("ACCOUNT_LOCKED: Tài khoản của bạn đã bị khóa hoặc tạm ngưng.");
        }

        var role = ResolveActorRole();

        var isParticipant = await directChatService.IsThreadParticipantAsync(
            userId,
            role,
            threadId,
            Context.ConnectionAborted);

        if (!isParticipant)
        {
            throw new HubException("Bạn không có quyền tham gia luồng trò chuyện này.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(threadId), Context.ConnectionAborted);
    }

    public async Task LeaveThread(Guid threadId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(threadId), Context.ConnectionAborted);
    }

    public async Task<DirectChatMessageDto> SendMessage(Guid threadId, string? text, string? imageUrl)
    {
        var userId = GetCurrentUserId();
        if (await userLockCache.IsUserLockedAsync(userId, Context.ConnectionAborted))
        {
            throw new HubException("ACCOUNT_LOCKED: Tài khoản của bạn đã bị khóa hoặc tạm ngưng.");
        }

        var role = ResolveActorRole();
        var ipAddress = Context.GetHttpContext()?.Connection.RemoteIpAddress?.MapToIPv4().ToString();

        try
        {
            return await directChatService.SendMessageAsync(
                userId,
                role,
                threadId,
                text,
                imageUrl,
                ipAddress,
                Context.ConnectionAborted);
        }
        catch (DomainException ex)
        {
            throw new HubException($"{ex.Code}: {ex.Message}");
        }
    }

    private Guid GetCurrentUserId()
    {
        var raw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? Context.User?.FindFirstValue("sub");

        return Guid.TryParse(raw, out var userId)
            ? userId
            : throw new HubException("Vui lòng đăng nhập để tiếp tục.");
    }

    private UserRole ResolveActorRole()
    {
        var principal = Context.User;
        if (principal is null)
        {
            throw new HubException("Bạn không có quyền thực hiện thao tác này.");
        }

        if (principal.IsInRole(nameof(UserRole.Admin))) return UserRole.Admin;
        if (principal.IsInRole(nameof(UserRole.PT))) return UserRole.PT;
        if (principal.IsInRole(nameof(UserRole.Member))) return UserRole.Member;
        if (principal.IsInRole(nameof(UserRole.Staff))) return UserRole.Staff;

        var raw = principal.FindFirstValue(ClaimTypes.Role);
        if (Enum.TryParse<UserRole>(raw, ignoreCase: true, out var role))
        {
            return role;
        }

        throw new HubException("Bạn không có quyền thực hiện thao tác này.");
    }
}
