using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

/// <summary>
/// X-03 (BR-30): Khi đổi huấn luyện viên phụ trách gói PT, chuyển luồng chat với PT cũ sang chế độ chỉ đọc
/// (bảo toàn toàn bộ lịch sử) và tạo sẵn luồng chat mới với PT mới nếu chưa tồn tại.
/// </summary>
public sealed class DirectChatPtReassignmentHook(
    SmartFitnessDbContext dbContext,
    ISubscriptionGateService subscriptionGateService,
    IChatRealtimeNotifier realtimeNotifier,
    TimeProvider? timeProvider = null) : IPtReassignmentHook
{
    private DateTimeOffset UtcNow => timeProvider?.GetUtcNow() ?? VietnamTime.NowUtc;

    public async Task OnPtReassignedAsync(
        Guid subscriptionId,
        Guid memberId,
        Guid oldPtId,
        Guid newPtId,
        CancellationToken ct = default)
    {
        var nowUtc = UtcNow;
        var notifications = new List<(Guid ThreadId, bool IsReadOnly, string? Reason)>();
        var hasChanges = false;

        var oldThread = await dbContext.DirectChatThreads
            .FirstOrDefaultAsync(t => t.SubscriptionId == subscriptionId && t.PtId == oldPtId, ct);

        if (oldThread is not null &&
            (!oldThread.IsReadOnly ||
             !string.Equals(oldThread.ReadOnlyReason, DirectChatService.ReasonPtReassigned, StringComparison.Ordinal)))
        {
            oldThread.IsReadOnly = true;
            oldThread.ReadOnlyReason = DirectChatService.ReasonPtReassigned;
            oldThread.UpdatedAt = nowUtc;
            hasChanges = true;
            notifications.Add((oldThread.Id, true, oldThread.ReadOnlyReason));
        }

        var subscription = await dbContext.Subscriptions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == subscriptionId, ct);

        var hvStatus = await subscriptionGateService.GetMemberStatusAsync(memberId, ct);
        var (newReadOnly, newReason) = DirectChatService.EvaluateReadOnlyState(
            subscription,
            newPtId,
            hvStatus,
            nowUtc);

        var newSiblingThreads = await dbContext.DirectChatThreads
            .Where(t => t.MemberId == memberId && t.PtId == newPtId)
            .OrderByDescending(t => t.LastMessageAt ?? t.UpdatedAt)
            .ThenByDescending(t => t.CreatedAt)
            .ToListAsync(ct);

        var newThread = newSiblingThreads.FirstOrDefault(t => t.SubscriptionId == subscriptionId)
            ?? newSiblingThreads.FirstOrDefault(t =>
                !string.Equals(t.ReadOnlyReason, DirectChatService.ReasonPtReassigned, StringComparison.Ordinal))
            ?? newSiblingThreads.FirstOrDefault();

        if (newThread is null)
        {
            newThread = new DirectChatThread
            {
                Id = Guid.NewGuid(),
                MemberId = memberId,
                PtId = newPtId,
                SubscriptionId = subscriptionId,
                IsReadOnly = newReadOnly,
                ReadOnlyReason = newReason,
                LastMessageAt = null,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            dbContext.DirectChatThreads.Add(newThread);
            hasChanges = true;
        }
        else
        {
            if (newThread.SubscriptionId != subscriptionId &&
                newSiblingThreads.All(t => t.SubscriptionId != subscriptionId))
            {
                newThread.SubscriptionId = subscriptionId;
                newThread.UpdatedAt = nowUtc;
                hasChanges = true;
            }

            if (newThread.IsReadOnly != newReadOnly ||
                !string.Equals(newThread.ReadOnlyReason, newReason, StringComparison.Ordinal))
            {
                newThread.IsReadOnly = newReadOnly;
                newThread.ReadOnlyReason = newReason;
                newThread.UpdatedAt = nowUtc;
                hasChanges = true;
                notifications.Add((newThread.Id, newThread.IsReadOnly, newThread.ReadOnlyReason));
            }
        }

        if (hasChanges)
        {
            await dbContext.SaveChangesAsync(ct);

            foreach (var item in notifications)
            {
                await realtimeNotifier.NotifyThreadReadOnlyChangedAsync(
                    item.ThreadId,
                    item.IsReadOnly,
                    item.Reason,
                    ct);
            }
        }
    }
}

/// <summary>
/// X-02 (BR-12, BR-36): Khi bảo lưu gói hội viên (sau khi PtBookingFreezeHook đã xác nhận không còn lịch Approved),
/// chuyển các luồng chat trực tiếp của hội viên sang chế độ chỉ đọc; khi mở lại gói, EvaluateAndSyncReadOnlyAsync
/// sẽ tự động khôi phục quyền gửi tin nhắn nếu gói PT vẫn hợp lệ.
/// </summary>
public sealed class DirectChatFreezeHook(
    SmartFitnessDbContext dbContext,
    IChatRealtimeNotifier realtimeNotifier,
    TimeProvider? timeProvider = null) : ISubscriptionFreezeHook
{
    private DateTimeOffset UtcNow => timeProvider?.GetUtcNow() ?? VietnamTime.NowUtc;

    public async Task ValidateAndHandleBookingsOnFreezeAsync(
        Guid memberId,
        Guid subscriptionId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        var nowUtc = UtcNow;

        var threads = await dbContext.DirectChatThreads
            .Where(t => t.MemberId == memberId)
            .ToListAsync(ct);

        if (threads.Count == 0)
        {
            return;
        }

        var changedThreads = new List<DirectChatThread>();
        foreach (var thread in threads)
        {
            if (thread.IsReadOnly &&
                string.Equals(thread.ReadOnlyReason, DirectChatService.ReasonMembershipFrozen, StringComparison.Ordinal))
            {
                continue;
            }

            // Không ghi đè lý do đã đổi PT để tránh mất thông tin luồng PT cũ.
            if (thread.IsReadOnly &&
                string.Equals(thread.ReadOnlyReason, DirectChatService.ReasonPtReassigned, StringComparison.Ordinal))
            {
                continue;
            }

            thread.IsReadOnly = true;
            thread.ReadOnlyReason = DirectChatService.ReasonMembershipFrozen;
            thread.UpdatedAt = nowUtc;
            changedThreads.Add(thread);
        }

        if (changedThreads.Count == 0)
        {
            return;
        }

        await dbContext.SaveChangesAsync(ct);

        foreach (var thread in changedThreads)
        {
            await realtimeNotifier.NotifyThreadReadOnlyChangedAsync(
                thread.Id,
                true,
                thread.ReadOnlyReason,
                ct);
        }
    }
}
