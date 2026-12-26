using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;

namespace SmartFitness.Infra.BackgroundJobs;

public sealed class BookingBackgroundJobs(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService)
{
    public const int BatchSize = 100;

    /// <summary>
    /// BR-33: Tự động hết hạn các lịch đặt PT chờ duyệt trước giờ bắt đầu 1 giờ hoặc sau khi tạo 24 giờ,
    /// đồng thời hoàn lại buổi đang tạm giữ (HeldSessions).
    /// </summary>
    public async Task<int> ExpireUnapprovedBookingsAsync(CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;
        var startCutoff = nowUtc.AddHours(BookingSlotRules.ApprovalCutoffBeforeStartHours);
        var createdCutoff = nowUtc.AddHours(-BookingSlotRules.ApprovalMaxAgeHours);

        var candidates = await dbContext.PtBookings
            .Include(b => b.Subscription)
            .Where(b =>
                b.Status == PtBookingStatus.Pending &&
                (b.StartAt <= startCutoff || b.UpdatedAt <= createdCutoff || b.CreatedAt <= createdCutoff))
            .OrderBy(b => b.StartAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        var expired = candidates
            .Where(b =>
            {
                var pendingSinceUtc = b.UpdatedAt > b.CreatedAt ? b.UpdatedAt : b.CreatedAt;
                return BookingSlotRules.IsApprovalExpired(b.StartAt, pendingSinceUtc, nowUtc);
            })
            .ToList();

        if (expired.Count == 0)
        {
            return 0;
        }

        var refundedCount = 0;
        var expiredIds = new List<Guid>(expired.Count);

        foreach (var booking in expired)
        {
            booking.Status = PtBookingStatus.ExpiredApproval;
            booking.CancelReason = "Tự động hết hạn do quá thời gian chờ PT duyệt";
            booking.UpdatedAt = nowUtc;

            if (booking.HoldSessionActive)
            {
                var subscription = booking.Subscription ??
                    await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == booking.SubscriptionId, ct);
                PtBookingService.ReleaseHeldSession(booking, subscription, nowUtc);
                refundedCount++;
            }

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = PtBookingStatus.Pending,
                ToStatus = PtBookingStatus.ExpiredApproval,
                ActorId = null,
                Note = "Tự động hết hạn duyệt theo BR-33",
                CreatedAt = nowUtc
            });

            expiredIds.Add(booking.Id);
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: null,
            actorRole: "System",
            action: "BOOKINGS_EXPIRED_APPROVAL_BATCH",
            entity: "pt_bookings",
            entityId: null,
            metadata: new
            {
                expiredCount = expiredIds.Count,
                refundedHeldCount = refundedCount,
                bookingIds = expiredIds
            },
            ipAddress: null,
            ct: ct);

        return expiredIds.Count;
    }

    /// <summary>
    /// BR-19: Tự động hoàn tất các buổi tập PT đã quá hạn 24 giờ hội viên không xác nhận hoặc khiếu nại,
    /// đồng thời tiêu thụ buổi đang tạm giữ (UsedSessions += 1, chuyển Depleted nếu đã hết buổi).
    /// </summary>
    public async Task<int> AutoCompleteBookings24hAsync(CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;

        var expiredCompletions = await dbContext.PtBookings
            .Include(b => b.Subscription)
            .Where(b =>
                b.Status == PtBookingStatus.PtCompletedPendingMember &&
                b.MemberConfirmDeadlineAt != null &&
                b.MemberConfirmDeadlineAt <= nowUtc)
            .OrderBy(b => b.MemberConfirmDeadlineAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        if (expiredCompletions.Count == 0)
        {
            return 0;
        }

        var consumedCount = 0;
        var completedIds = new List<Guid>(expiredCompletions.Count);

        foreach (var booking in expiredCompletions)
        {
            booking.Status = PtBookingStatus.Completed;
            booking.UpdatedAt = nowUtc;

            if (booking.HoldSessionActive)
            {
                var subscription = booking.Subscription ??
                    await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == booking.SubscriptionId, ct);
                PtBookingService.ConsumeHeldSession(booking, subscription, nowUtc);
                consumedCount++;
            }

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = PtBookingStatus.PtCompletedPendingMember,
                ToStatus = PtBookingStatus.Completed,
                ActorId = null,
                Note = "Tự động hoàn tất sau 24 giờ hội viên không phản hồi theo BR-19",
                CreatedAt = nowUtc
            });

            completedIds.Add(booking.Id);
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: null,
            actorRole: "System",
            action: "BOOKINGS_AUTO_COMPLETED_24H_BATCH",
            entity: "pt_bookings",
            entityId: null,
            metadata: new
            {
                completedCount = completedIds.Count,
                consumedSessionCount = consumedCount,
                bookingIds = completedIds
            },
            ipAddress: null,
            ct: ct);

        return completedIds.Count;
    }

    /// <summary>
    /// Giải phóng các lịch PT Approved đã quá hạn 48 giờ sau EndAt mà không được báo hoàn thành hoặc báo vắng mặt,
    /// tránh rò rỉ vĩnh viễn buổi đang tạm giữ (HeldSessions).
    /// </summary>
    public async Task<int> ReleaseStaleApprovedBookingsAsync(CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;
        var staleCutoff = nowUtc.AddHours(-48);

        var staleBookings = await dbContext.PtBookings
            .Include(b => b.Subscription)
            .Where(b =>
                b.Status == PtBookingStatus.Approved &&
                b.EndAt <= staleCutoff)
            .OrderBy(b => b.EndAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        if (staleBookings.Count == 0)
        {
            return 0;
        }

        var refundedCount = 0;
        var cancelledIds = new List<Guid>(staleBookings.Count);

        foreach (var booking in staleBookings)
        {
            booking.Status = PtBookingStatus.Cancelled;
            booking.CancelReason = "Tự động đóng và hoàn buổi do quá 48 giờ sau buổi tập không ghi nhận kết quả";
            booking.UpdatedAt = nowUtc;

            if (booking.HoldSessionActive)
            {
                var subscription = booking.Subscription ??
                    await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == booking.SubscriptionId, ct);
                PtBookingService.ReleaseHeldSession(booking, subscription, nowUtc);
                refundedCount++;
            }

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = PtBookingStatus.Approved,
                ToStatus = PtBookingStatus.Cancelled,
                ActorId = null,
                Note = "Tự động giải phóng buổi tạm giữ quá hạn 48 giờ",
                CreatedAt = nowUtc
            });

            cancelledIds.Add(booking.Id);
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: null,
            actorRole: "System",
            action: "BOOKINGS_STALE_APPROVED_RELEASED_BATCH",
            entity: "pt_bookings",
            entityId: null,
            metadata: new
            {
                releasedBookingCount = cancelledIds.Count,
                refundedHeldCount = refundedCount,
                bookingIds = cancelledIds
            },
            ipAddress: null,
            ct: ct);

        return cancelledIds.Count;
    }
}
