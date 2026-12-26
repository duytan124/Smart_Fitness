using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

/// <summary>
/// X-01 (BR-35): Khi Admin khóa tài khoản hội viên, tự động hủy tất cả lịch PT tương lai (Pending/Approved),
/// hoàn trả buổi đang tạm giữ (HeldSessions) và tuyệt đối không trừ buổi đã dùng (UsedSessions).
/// </summary>
public sealed class PtBookingMemberLockHook(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService) : IMemberLockHook
{
    public const string CancelNote = "Tài khoản hội viên bị khóa";

    public async Task OnMemberLockedAsync(Guid memberId, string reason, CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;

        var futureBookings = await dbContext.PtBookings
            .Include(b => b.Subscription)
            .Where(b =>
                b.MemberId == memberId &&
                b.StartAt > nowUtc &&
                (b.Status == PtBookingStatus.Pending || b.Status == PtBookingStatus.Approved))
            .ToListAsync(ct);

        if (futureBookings.Count == 0)
        {
            return;
        }

        var refundedCount = 0;
        var cancelledIds = new List<Guid>(futureBookings.Count);

        foreach (var booking in futureBookings)
        {
            var fromStatus = booking.Status;
            booking.Status = PtBookingStatus.Cancelled;
            booking.CancelReason = CancelNote;
            booking.UpdatedAt = nowUtc;

            if (booking.HoldSessionActive)
            {
                var subscription = booking.Subscription ??
                    await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == booking.SubscriptionId, ct);
                if (subscription is not null)
                {
                    subscription.HeldSessions = Math.Max(0, subscription.HeldSessions - 1);
                    subscription.UpdatedAt = nowUtc;
                }

                booking.HoldSessionActive = false;
                refundedCount++;
            }

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = PtBookingStatus.Cancelled,
                ActorId = null,
                Note = CancelNote,
                CreatedAt = nowUtc
            });

            cancelledIds.Add(booking.Id);
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: null,
            actorRole: "System",
            action: "BOOKINGS_CANCELLED_ON_MEMBER_LOCK",
            entity: "pt_bookings",
            entityId: memberId.ToString(),
            metadata: new
            {
                memberId,
                lockReason = reason,
                cancelledCount = cancelledIds.Count,
                refundedHeldCount = refundedCount,
                bookingIds = cancelledIds
            },
            ipAddress: null,
            ct: ct);
    }
}

/// <summary>
/// X-02 (BR-12): Khi bảo lưu gói hội viên, chặn 409 nếu có bất kỳ buổi PT Approved nào rơi vào khoảng bảo lưu;
/// nếu chỉ có Pending thì tự động hủy và hoàn lại buổi đang tạm giữ (HeldSessions).
/// </summary>
public sealed class PtBookingFreezeHook(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService) : ISubscriptionFreezeHook
{
    public const string CancelNote = "Tự động hủy do bảo lưu gói hội viên";

    public async Task ValidateAndHandleBookingsOnFreezeAsync(
        Guid memberId,
        Guid subscriptionId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        var todayVn = VietnamTime.Today;
        var effectiveFromDate = todayVn < fromDate ? todayVn : fromDate;
        var (rangeStartUtc, rangeEndUtc) = BookingSlotRules.ToVietnamDayRangeUtc(effectiveFromDate, toDate);

        var overlapping = await dbContext.PtBookings
            .Include(b => b.Subscription)
            .Where(b =>
                b.MemberId == memberId &&
                (b.Status == PtBookingStatus.Pending || b.Status == PtBookingStatus.Approved) &&
                b.StartAt < rangeEndUtc &&
                rangeStartUtc < b.EndAt)
            .ToListAsync(ct);

        if (overlapping.Count == 0)
        {
            return;
        }

        // Bắt buộc kiểm tra Approved trước khi sửa đổi bất kỳ bản ghi Pending nào.
        if (overlapping.Any(b => b.Status == PtBookingStatus.Approved))
        {
            throw new DomainException(
                "FREEZE_BLOCKED_BY_APPROVED_BOOKINGS",
                "Không thể bảo lưu vì còn buổi tập PT đã duyệt trong thời gian bảo lưu. Vui lòng hủy hoặc dời lịch trước.",
                409);
        }

        var nowUtc = VietnamTime.NowUtc;
        var refundedCount = 0;
        var cancelledIds = new List<Guid>(overlapping.Count);

        foreach (var booking in overlapping)
        {
            booking.Status = PtBookingStatus.Cancelled;
            booking.CancelReason = CancelNote;
            booking.UpdatedAt = nowUtc;

            if (booking.HoldSessionActive)
            {
                var subscription = booking.Subscription ??
                    await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == booking.SubscriptionId, ct);
                if (subscription is not null)
                {
                    subscription.HeldSessions = Math.Max(0, subscription.HeldSessions - 1);
                    subscription.UpdatedAt = nowUtc;
                }

                booking.HoldSessionActive = false;
                refundedCount++;
            }

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = PtBookingStatus.Pending,
                ToStatus = PtBookingStatus.Cancelled,
                ActorId = null,
                Note = CancelNote,
                CreatedAt = nowUtc
            });

            cancelledIds.Add(booking.Id);
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: null,
            actorRole: "System",
            action: "PENDING_BOOKINGS_CANCELLED_ON_FREEZE",
            entity: "pt_bookings",
            entityId: subscriptionId.ToString(),
            metadata: new
            {
                memberId,
                subscriptionId,
                fromDate = fromDate.ToString("yyyy-MM-dd"),
                toDate = toDate.ToString("yyyy-MM-dd"),
                cancelledCount = cancelledIds.Count,
                refundedHeldCount = refundedCount,
                bookingIds = cancelledIds
            },
            ipAddress: null,
            ct: ct);
    }
}
