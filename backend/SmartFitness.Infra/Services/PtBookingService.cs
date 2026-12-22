using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Booking;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class PtBookingService(
    SmartFitnessDbContext dbContext,
    ISubscriptionGateService subscriptionGateService,
    IEventLogService eventLogService) : IPtBookingService
{
    public const int MaxReasonLength = 500;

    public async Task<PtBookingDto> CreateBookingAsync(
        Guid memberId,
        CreateBookingRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var member = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct)
            ?? throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy tài khoản hội viên.", 404);

        if (member.IsLocked)
        {
            throw new DomainException(
                "ACCOUNT_LOCKED",
                "Tài khoản hội viên đang bị khóa. Không thể đặt lịch tập PT.",
                403);
        }

        var gateStatus = await subscriptionGateService.GetMemberStatusAsync(memberId, ct);
        if (gateStatus != SubscriptionStatus.Active)
        {
            throw new DomainException(
                "MEMBERSHIP_INACTIVE",
                "Gói hội viên của bạn chưa kích hoạt, đang bảo lưu hoặc đã hết hạn. Vui lòng gia hạn để đặt lịch PT.",
                403);
        }

        var ptProfile = await dbContext.PtProfiles
            .AsNoTracking()
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.UserId == request.PtId, ct)
            ?? throw new DomainException("PT_NOT_FOUND", "Không tìm thấy hồ sơ huấn luyện viên.", 404);

        if (!ptProfile.IsActive ||
            ptProfile.User is null ||
            ptProfile.User.Role != UserRole.PT ||
            ptProfile.User.IsLocked)
        {
            throw new DomainException(
                "PT_NOT_AVAILABLE",
                "Huấn luyện viên hiện không khả dụng để nhận lịch tập.",
                400);
        }

        var nowUtc = VietnamTime.NowUtc;
        var startUtc = request.StartAt.ToUniversalTime();
        var earliestBookableStart = nowUtc.AddHours(BookingSlotRules.ApprovalCutoffBeforeStartHours);
        if (startUtc <= earliestBookableStart)
        {
            throw new DomainException(
                "BOOKING_TOO_SOON",
                "Bạn cần đặt lịch trước giờ bắt đầu ít nhất 1 giờ để huấn luyện viên có thời gian duyệt.",
                400);
        }

        var endUtc = BookingSlotRules.ComputeEndAt(startUtc);

        var availabilities = await dbContext.PtWeeklyAvailabilities
            .AsNoTracking()
            .Where(a => a.PtId == request.PtId && a.IsActive)
            .ToListAsync(ct);

        if (!BookingSlotRules.IsWithinWeeklyAvailability(startUtc, endUtc, availabilities))
        {
            throw new DomainException(
                "BOOKING_OUTSIDE_AVAILABILITY",
                "Khung giờ bạn chọn nằm ngoài lịch rảnh hàng tuần của huấn luyện viên.",
                400);
        }

        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            var matchingPtSubscriptions = await dbContext.Subscriptions
                .Where(s =>
                    s.MemberId == memberId &&
                    s.Kind == SubscriptionKind.Pt &&
                    s.Status == SubscriptionRecordStatus.Active &&
                    s.EndAt > nowUtc &&
                    s.AssignedPtId == request.PtId)
                .OrderBy(s => s.EndAt)
                .ToListAsync(ct);

            if (matchingPtSubscriptions.Count == 0)
            {
                throw new DomainException(
                    "PT_SUBSCRIPTION_REQUIRED",
                    "Bạn chưa có gói PT đang hoạt động với huấn luyện viên này.",
                    400);
            }

            var subscription = matchingPtSubscriptions.FirstOrDefault(s =>
                (s.TotalSessions ?? 0) - s.UsedSessions - s.HeldSessions > 0)
                ?? throw new DomainException(
                    "PT_NO_AVAILABLE_SESSIONS",
                    "Gói PT của bạn không còn buổi khả dụng (các buổi còn lại đã dùng hoặc đang tạm giữ).",
                    409);

            var hasBlockedConflict = await dbContext.PtBlockedSlots
                .AsNoTracking()
                .AnyAsync(s =>
                    s.PtId == request.PtId &&
                    s.StartAt < endUtc &&
                    startUtc < s.EndAt, ct);

            if (hasBlockedConflict)
            {
                throw new DomainException(
                    "BOOKING_SLOT_BLOCKED",
                    "Huấn luyện viên đang bận trong khung giờ này. Vui lòng chọn khung giờ khác.",
                    409);
            }

            var hasPtConflict = await dbContext.PtBookings
                .AsNoTracking()
                .AnyAsync(b =>
                    b.PtId == request.PtId &&
                    (b.Status == PtBookingStatus.Pending || b.Status == PtBookingStatus.Approved) &&
                    b.StartAt < endUtc &&
                    startUtc < b.EndAt, ct);

            if (hasPtConflict)
            {
                throw new DomainException(
                    "BOOKING_SLOT_TAKEN",
                    "Khung giờ này đã có người đặt. Vui lòng chọn khung giờ khác.",
                    409);
            }

            var hasMemberConflict = await dbContext.PtBookings
                .AsNoTracking()
                .AnyAsync(b =>
                    b.MemberId == memberId &&
                    (b.Status == PtBookingStatus.Pending || b.Status == PtBookingStatus.Approved) &&
                    b.StartAt < endUtc &&
                    startUtc < b.EndAt, ct);

            if (hasMemberConflict)
            {
                throw new DomainException(
                    "MEMBER_BOOKING_CONFLICT",
                    "Bạn đã có một buổi tập PT khác trùng khung giờ này.",
                    409);
            }

            var booking = new PtBooking
            {
                Id = Guid.NewGuid(),
                MemberId = memberId,
                PtId = request.PtId,
                SubscriptionId = subscription.Id,
                StartAt = startUtc,
                EndAt = endUtc,
                Status = PtBookingStatus.Pending,
                SessionRateSnapshotVnd = ptProfile.SessionRateVnd,
                HoldSessionActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };

            subscription.HeldSessions += 1;
            subscription.UpdatedAt = nowUtc;

            var history = new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = null,
                ToStatus = PtBookingStatus.Pending,
                ActorId = memberId,
                Note = "Hội viên đặt lịch tập PT 120 phút",
                CreatedAt = nowUtc
            };

            dbContext.PtBookings.Add(booking);
            dbContext.BookingStatusHistories.Add(history);
            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: nameof(UserRole.Member),
                action: "BOOKING_CREATED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId,
                    ptId = booking.PtId,
                    subscriptionId = booking.SubscriptionId,
                    startAt = booking.StartAt,
                    endAt = booking.EndAt,
                    sessionRateSnapshotVnd = booking.SessionRateSnapshotVnd,
                    holdSessionActive = booking.HoldSessionActive
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            return MapBooking(booking, member.FullName, ptProfile.User.FullName);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg &&
                                           pg.SqlState == PostgresErrorCodes.ExclusionViolation)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(ct);
            }

            throw new DomainException(
                "BOOKING_SLOT_TAKEN",
                "Khung giờ này đã có người đặt. Vui lòng chọn khung giờ khác.",
                409,
                ex);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(ct);
            }
            throw;
        }
    }

    public async Task<PtBookingDto> ApproveBookingAsync(
        Guid ptId,
        Guid bookingId,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            var booking = await dbContext.PtBookings
                .Include(b => b.Member)
                .Include(b => b.Pt)
                .FirstOrDefaultAsync(b => b.Id == bookingId, ct)
                ?? throw new DomainException("BOOKING_NOT_FOUND", "Không tìm thấy lịch tập PT.", 404);

            if (booking.PtId != ptId)
            {
                throw new DomainException(
                    "BOOKING_NOT_OWNER",
                    "Chỉ huấn luyện viên phụ trách buổi tập này mới có thể duyệt lịch.",
                    403);
            }

            if (booking.Status != PtBookingStatus.Pending)
            {
                throw new DomainException(
                    "BOOKING_INVALID_STATUS",
                    $"Không thể duyệt lịch đang ở trạng thái '{booking.Status.ToVietnameseLabel()}'.",
                    409);
            }

            if (BookingSlotRules.IsApprovalExpired(booking.StartAt, booking.CreatedAt, nowUtc))
            {
                throw new DomainException(
                    "BOOKING_APPROVAL_EXPIRED",
                    "Lịch đặt đã quá hạn duyệt (trước giờ tập 1 giờ hoặc quá 24 giờ kể từ lúc tạo).",
                    409);
            }

            var fromStatus = booking.Status;
            booking.Status = PtBookingStatus.Approved;
            booking.UpdatedAt = nowUtc;

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = PtBookingStatus.Approved,
                ActorId = ptId,
                Note = "Huấn luyện viên đã duyệt lịch tập",
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: ptId,
                actorRole: nameof(UserRole.PT),
                action: "BOOKING_APPROVED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId = booking.MemberId,
                    ptId = booking.PtId,
                    subscriptionId = booking.SubscriptionId,
                    startAt = booking.StartAt,
                    endAt = booking.EndAt,
                    holdSessionActive = booking.HoldSessionActive
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            return MapBooking(
                booking,
                booking.Member?.FullName ?? string.Empty,
                booking.Pt?.FullName ?? string.Empty);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(ct);
            }
            throw;
        }
    }

    public async Task<PtBookingDto> RejectBookingAsync(
        Guid ptId,
        Guid bookingId,
        string? reason,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is not null && trimmedReason.Length > MaxReasonLength)
        {
            throw new DomainException(
                "REJECT_REASON_TOO_LONG",
                "Lý do từ chối không được vượt quá 500 ký tự.",
                400);
        }

        var nowUtc = VietnamTime.NowUtc;
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            var booking = await dbContext.PtBookings
                .Include(b => b.Member)
                .Include(b => b.Pt)
                .Include(b => b.Subscription)
                .FirstOrDefaultAsync(b => b.Id == bookingId, ct)
                ?? throw new DomainException("BOOKING_NOT_FOUND", "Không tìm thấy lịch tập PT.", 404);

            if (booking.PtId != ptId)
            {
                throw new DomainException(
                    "BOOKING_NOT_OWNER",
                    "Chỉ huấn luyện viên phụ trách buổi tập này mới có thể từ chối lịch.",
                    403);
            }

            if (booking.Status != PtBookingStatus.Pending)
            {
                throw new DomainException(
                    "BOOKING_INVALID_STATUS",
                    $"Không thể từ chối lịch đang ở trạng thái '{booking.Status.ToVietnameseLabel()}'.",
                    409);
            }

            var fromStatus = booking.Status;
            booking.Status = PtBookingStatus.Rejected;
            booking.CancelReason = trimmedReason;
            booking.CancelledByUserId = ptId;
            booking.UpdatedAt = nowUtc;

            var refundedHeld = false;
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
                refundedHeld = true;
            }

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = PtBookingStatus.Rejected,
                ActorId = ptId,
                Note = trimmedReason ?? "Huấn luyện viên từ chối lịch tập",
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: ptId,
                actorRole: nameof(UserRole.PT),
                action: "BOOKING_REJECTED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId = booking.MemberId,
                    ptId = booking.PtId,
                    subscriptionId = booking.SubscriptionId,
                    refundedHeldSession = refundedHeld,
                    reason = trimmedReason
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            return MapBooking(
                booking,
                booking.Member?.FullName ?? string.Empty,
                booking.Pt?.FullName ?? string.Empty);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(ct);
            }
            throw;
        }
    }

    public async Task<IReadOnlyList<PtBookingDto>> ListBookingsAsync(
        Guid viewerUserId,
        string viewerRole,
        string? status = null,
        Guid? ptId = null,
        Guid? memberId = null,
        CancellationToken ct = default)
    {
        var query = dbContext.PtBookings
            .AsNoTracking()
            .Include(b => b.Member)
            .Include(b => b.Pt)
            .AsQueryable();

        if (string.Equals(viewerRole, nameof(UserRole.Member), StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(b => b.MemberId == viewerUserId);
        }
        else if (string.Equals(viewerRole, nameof(UserRole.PT), StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(b => b.PtId == viewerUserId);
        }
        else if (string.Equals(viewerRole, nameof(UserRole.Admin), StringComparison.OrdinalIgnoreCase))
        {
            if (ptId.HasValue && ptId.Value != Guid.Empty)
            {
                query = query.Where(b => b.PtId == ptId.Value);
            }

            if (memberId.HasValue && memberId.Value != Guid.Empty)
            {
                query = query.Where(b => b.MemberId == memberId.Value);
            }
        }
        else
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền xem danh sách lịch tập PT.",
                403);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<PtBookingStatus>(status.Trim(), ignoreCase: true, out var parsedStatus))
            {
                throw new DomainException(
                    "BOOKING_STATUS_INVALID",
                    "Trạng thái lịch tập không hợp lệ.",
                    400);
            }

            query = query.Where(b => b.Status == parsedStatus);
        }

        var bookings = await query
            .OrderByDescending(b => b.StartAt)
            .ToListAsync(ct);

        return bookings
            .Select(b => MapBooking(
                b,
                b.Member?.FullName ?? string.Empty,
                b.Pt?.FullName ?? string.Empty))
            .ToList();
    }

    internal static PtBookingDto MapBooking(PtBooking b, string memberName, string ptName) => new(
        Id: b.Id,
        MemberId: b.MemberId,
        MemberName: memberName,
        PtId: b.PtId,
        PtName: ptName,
        SubscriptionId: b.SubscriptionId,
        StartAt: b.StartAt,
        EndAt: b.EndAt,
        DurationMinutes: BookingSlotRules.FixedSessionMinutes,
        Status: b.Status.ToString(),
        StatusLabel: b.Status.ToVietnameseLabel(),
        SessionRateSnapshotVnd: b.SessionRateSnapshotVnd,
        HoldSessionActive: b.HoldSessionActive,
        CancelReason: b.CancelReason,
        CancelledByUserId: b.CancelledByUserId,
        PtCompletedAt: b.PtCompletedAt,
        MemberConfirmDeadlineAt: b.MemberConfirmDeadlineAt,
        DisputeReason: b.DisputeReason,
        DisputeDeadlineAt: b.DisputeDeadlineAt,
        AdminResolutionNote: b.AdminResolutionNote,
        CreatedAt: b.CreatedAt,
        UpdatedAt: b.UpdatedAt);
}
