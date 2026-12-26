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
    IEventLogService eventLogService,
    IEnumerable<IPtViolationRecorder>? violationRecorders = null,
    INotificationService? notificationService = null) : IPtBookingService
{
    public const int MaxReasonLength = 500;
    public const string OutcomeCompleteSession = "CompleteSession";
    public const string OutcomeRefundMember = "RefundMember";
    public const string ViolationCancelGe3h = "CancelGe3h";
    public const string ViolationCancelLt3h = "CancelLt3h";
    public const string ViolationPtNoShow = "PtNoShow";

    private readonly IReadOnlyList<IPtViolationRecorder> _violationRecorders =
        violationRecorders?.ToList() ?? [];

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
            if (isRelational)
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM subscriptions WHERE member_id = {memberId} AND kind = 'Pt' FOR UPDATE",
                    ct);
            }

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

            var validWindowSubs = matchingPtSubscriptions
                .Where(s => s.EndAt >= endUtc)
                .ToList();

            if (validWindowSubs.Count == 0)
            {
                throw new DomainException(
                    "BOOKING_PAST_SUBSCRIPTION_EXPIRY",
                    "Khung giờ tập vượt quá thời hạn hiệu lực của gói PT hiện tại.",
                    400);
            }

            var subscription = validWindowSubs.FirstOrDefault(s =>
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

            await TryNotifyAsync(
                booking.PtId,
                NotificationType.BookingUpdate,
                "Yêu cầu đặt lịch tập PT mới",
                $"Hội viên {member.FullName} vừa đặt buổi tập lúc {VietnamTime.FormatTime(booking.StartAt)} ngày {VietnamTime.FormatDate(booking.StartAt)}.",
                "/pt/schedule",
                ct);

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

            var pendingSinceUtc = booking.UpdatedAt > booking.CreatedAt
                ? booking.UpdatedAt
                : booking.CreatedAt;

            if (BookingSlotRules.IsApprovalExpired(booking.StartAt, pendingSinceUtc, nowUtc))
            {
                throw new DomainException(
                    "BOOKING_APPROVAL_EXPIRED",
                    "Lịch đặt đã quá hạn duyệt (trước giờ tập 1 giờ hoặc quá 24 giờ kể từ lúc gửi yêu cầu).",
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

            await TryNotifyAsync(
                booking.MemberId,
                NotificationType.BookingUpdate,
                "Lịch tập PT đã được duyệt",
                $"HLV {booking.Pt?.FullName ?? "PT"} đã duyệt buổi tập lúc {VietnamTime.FormatTime(booking.StartAt)} ngày {VietnamTime.FormatDate(booking.StartAt)}.",
                "/member/bookings",
                ct);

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
                ReleaseHeldSession(booking, subscription, nowUtc);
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

            await TryNotifyAsync(
                booking.MemberId,
                NotificationType.BookingUpdate,
                "Yêu cầu đặt lịch PT bị từ chối",
                $"Buổi tập lúc {VietnamTime.FormatTime(booking.StartAt)} ngày {VietnamTime.FormatDate(booking.StartAt)} chưa được duyệt{(trimmedReason is not null ? $": {trimmedReason}" : ".")}",
                "/member/bookings",
                ct);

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

    public async Task<PtBookingDto> CancelAsync(
        Guid actorId,
        UserRole role,
        Guid bookingId,
        string? reason,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var trimmedReason = NormalizeOptionalText(reason, "CANCEL_REASON_TOO_LONG", "Lý do hủy lịch");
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

            var fromStatus = booking.Status;
            PtBookingStatus toStatus;
            var consumedSession = false;
            var releasedHeldSession = false;
            string? violationType = null;
            string historyNote;

            var subscription = booking.Subscription ??
                await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == booking.SubscriptionId, ct);

            switch (role)
            {
                case UserRole.Member:
                {
                    if (booking.MemberId != actorId)
                    {
                        throw new DomainException(
                            "BOOKING_NOT_OWNER",
                            "Bạn chỉ có thể hủy lịch tập PT của chính mình.",
                            403);
                    }

                    if (booking.Status is not (PtBookingStatus.Pending or PtBookingStatus.Approved))
                    {
                        throw new DomainException(
                            "BOOKING_INVALID_STATUS",
                            $"Không thể hủy lịch đang ở trạng thái '{booking.Status.ToVietnameseLabel()}'.",
                            409);
                    }

                    if (booking.Status == PtBookingStatus.Pending ||
                        PtBookingStateMachine.IsEarlyCancel(booking.StartAt, nowUtc))
                    {
                        toStatus = PtBookingStatus.Cancelled;
                        if (booking.HoldSessionActive)
                        {
                            ReleaseHeldSession(booking, subscription, nowUtc);
                            releasedHeldSession = true;
                        }
                        historyNote = trimmedReason ?? "Hội viên hủy lịch trước giờ tập tối thiểu 3 giờ (không mất buổi)";
                    }
                    else
                    {
                        toStatus = PtBookingStatus.LateCancelled;
                        if (booking.HoldSessionActive)
                        {
                            ConsumeHeldSession(booking, subscription, nowUtc);
                            consumedSession = true;
                        }
                        historyNote = trimmedReason ?? "Hội viên hủy lịch muộn trong vòng 3 giờ (trừ 1 buổi)";
                    }
                    break;
                }
                case UserRole.PT:
                {
                    if (booking.PtId != actorId)
                    {
                        throw new DomainException(
                            "BOOKING_NOT_OWNER",
                            "Chỉ huấn luyện viên phụ trách buổi tập này mới có thể hủy lịch.",
                            403);
                    }

                    if (booking.Status != PtBookingStatus.Approved)
                    {
                        throw new DomainException(
                            "BOOKING_INVALID_STATUS",
                            $"Huấn luyện viên chỉ có thể hủy lịch đã duyệt (trạng thái hiện tại: '{booking.Status.ToVietnameseLabel()}').",
                            409);
                    }

                    if (nowUtc >= booking.StartAt)
                    {
                        throw new DomainException(
                            "CANCEL_AFTER_START_FORBIDDEN",
                            "Không thể hủy lịch sau khi buổi tập đã đến giờ bắt đầu. Vui lòng ghi nhận hoàn thành hoặc vắng mặt.",
                            409);
                    }

                    if (string.IsNullOrWhiteSpace(trimmedReason))
                    {
                        throw new DomainException(
                            "CANCEL_REASON_REQUIRED",
                            "Huấn luyện viên bắt buộc phải nhập lý do hủy lịch.",
                            400);
                    }

                    toStatus = PtBookingStatus.Cancelled;
                    if (booking.HoldSessionActive)
                    {
                        ReleaseHeldSession(booking, subscription, nowUtc);
                        releasedHeldSession = true;
                    }

                    violationType = PtBookingStateMachine.IsEarlyCancel(booking.StartAt, nowUtc)
                        ? ViolationCancelGe3h
                        : ViolationCancelLt3h;
                    historyNote = trimmedReason;
                    break;
                }
                case UserRole.Admin:
                {
                    if (booking.Status is not (PtBookingStatus.Pending or PtBookingStatus.Approved))
                    {
                        throw new DomainException(
                            "BOOKING_INVALID_STATUS",
                            $"Không thể hủy lịch đang ở trạng thái '{booking.Status.ToVietnameseLabel()}'.",
                            409);
                    }

                    if (string.IsNullOrWhiteSpace(trimmedReason))
                    {
                        throw new DomainException(
                            "CANCEL_REASON_REQUIRED",
                            "Quản trị viên bắt buộc phải nhập lý do hủy lịch.",
                            400);
                    }

                    toStatus = PtBookingStatus.Cancelled;
                    if (booking.HoldSessionActive)
                    {
                        ReleaseHeldSession(booking, subscription, nowUtc);
                        releasedHeldSession = true;
                    }
                    historyNote = trimmedReason;
                    break;
                }
                default:
                    throw new DomainException(
                        "FORBIDDEN",
                        "Bạn không có quyền hủy lịch tập PT.",
                        403);
            }

            booking.Status = toStatus;
            booking.CancelReason = trimmedReason;
            booking.CancelledByUserId = actorId;
            booking.UpdatedAt = nowUtc;

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = toStatus,
                ActorId = actorId,
                Note = historyNote,
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            if (violationType is not null && trimmedReason is not null)
            {
                await RecordPtViolationAsync(booking.PtId, booking.Id, violationType, trimmedReason, nowUtc, ct);
            }

            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: role.ToString(),
                action: toStatus == PtBookingStatus.LateCancelled ? "BOOKING_LATE_CANCELLED" : "BOOKING_CANCELLED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId = booking.MemberId,
                    ptId = booking.PtId,
                    subscriptionId = booking.SubscriptionId,
                    fromStatus = fromStatus.ToString(),
                    toStatus = toStatus.ToString(),
                    consumedSession,
                    releasedHeldSession,
                    violationType,
                    reason = trimmedReason
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            var timeDesc = $"{VietnamTime.FormatTime(booking.StartAt)} ngày {VietnamTime.FormatDate(booking.StartAt)}";
            if (role == UserRole.Member)
            {
                await TryNotifyAsync(
                    booking.PtId,
                    NotificationType.BookingUpdate,
                    toStatus == PtBookingStatus.LateCancelled ? "Hội viên hủy lịch tập muộn" : "Hội viên đã hủy lịch tập PT",
                    $"Hội viên {booking.Member?.FullName ?? string.Empty} đã hủy buổi tập lúc {timeDesc}.",
                    "/pt/schedule",
                    ct);
            }
            else
            {
                await TryNotifyAsync(
                    booking.MemberId,
                    NotificationType.BookingUpdate,
                    "Lịch tập PT đã bị hủy",
                    $"Buổi tập lúc {timeDesc} đã được hủy{(trimmedReason is not null ? $": {trimmedReason}" : ".")}",
                    "/member/bookings",
                    ct);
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

    public async Task<PtBookingDto> RescheduleAsync(
        Guid memberId,
        Guid bookingId,
        DateTimeOffset newStartAt,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;
        var newStartUtc = newStartAt.ToUniversalTime();
        var newEndUtc = BookingSlotRules.ComputeEndAt(newStartUtc);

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

            if (booking.MemberId != memberId)
            {
                throw new DomainException(
                    "BOOKING_NOT_OWNER",
                    "Bạn chỉ có thể đổi lịch tập PT của chính mình.",
                    403);
            }

            if (booking.Member is not null && booking.Member.IsLocked)
            {
                throw new DomainException(
                    "ACCOUNT_LOCKED",
                    "Tài khoản hội viên đang bị khóa. Không thể đổi lịch tập PT.",
                    403);
            }

            var memberGateStatus = await subscriptionGateService.GetMemberStatusAsync(memberId, ct);
            if (memberGateStatus != SubscriptionStatus.Active)
            {
                throw new DomainException(
                    "MEMBERSHIP_INACTIVE",
                    "Gói hội viên chưa kích hoạt, đang bảo lưu hoặc đã hết hạn. Không thể đổi lịch tập PT.",
                    403);
            }

            if (booking.Subscription is not null &&
                (booking.Subscription.Status != SubscriptionRecordStatus.Active ||
                 booking.Subscription.EndAt < newEndUtc))
            {
                throw new DomainException(
                    "BOOKING_PAST_SUBSCRIPTION_EXPIRY",
                    "Khung giờ mới nằm ngoài thời hạn hiệu lực của gói PT hiện tại.",
                    400);
            }

            if (booking.Status is not (PtBookingStatus.Pending or PtBookingStatus.Approved))
            {
                throw new DomainException(
                    "BOOKING_INVALID_STATUS",
                    $"Không thể đổi lịch đang ở trạng thái '{booking.Status.ToVietnameseLabel()}'.",
                    409);
            }

            if (!PtBookingStateMachine.IsEarlyCancel(booking.StartAt, nowUtc))
            {
                throw new DomainException(
                    "RESCHEDULE_TOO_LATE",
                    "Chỉ có thể đổi lịch trước giờ bắt đầu tối thiểu 3 giờ.",
                    400);
            }

            var earliestBookableStart = nowUtc.AddHours(BookingSlotRules.ApprovalCutoffBeforeStartHours);
            if (newStartUtc <= earliestBookableStart)
            {
                throw new DomainException(
                    "RESCHEDULE_TOO_SOON",
                    "Khung giờ mới phải cách thời điểm hiện tại ít nhất 1 giờ để huấn luyện viên có thời gian duyệt.",
                    400);
            }

            var ptProfile = await dbContext.PtProfiles
                .AsNoTracking()
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.UserId == booking.PtId, ct);

            if (ptProfile is null ||
                !ptProfile.IsActive ||
                ptProfile.User is null ||
                ptProfile.User.Role != UserRole.PT ||
                ptProfile.User.IsLocked)
            {
                throw new DomainException(
                    "PT_NOT_AVAILABLE",
                    "Huấn luyện viên hiện không khả dụng để đổi lịch tập.",
                    400);
            }

            var availabilities = await dbContext.PtWeeklyAvailabilities
                .AsNoTracking()
                .Where(a => a.PtId == booking.PtId && a.IsActive)
                .ToListAsync(ct);

            if (!BookingSlotRules.IsWithinWeeklyAvailability(newStartUtc, newEndUtc, availabilities))
            {
                throw new DomainException(
                    "BOOKING_OUTSIDE_AVAILABILITY",
                    "Khung giờ mới nằm ngoài lịch rảnh hàng tuần của huấn luyện viên.",
                    400);
            }

            var hasBlockedConflict = await dbContext.PtBlockedSlots
                .AsNoTracking()
                .AnyAsync(s =>
                    s.PtId == booking.PtId &&
                    s.StartAt < newEndUtc &&
                    newStartUtc < s.EndAt, ct);

            if (hasBlockedConflict)
            {
                throw new DomainException(
                    "BOOKING_SLOT_BLOCKED",
                    "Huấn luyện viên đang bận trong khung giờ mới này. Vui lòng chọn khung giờ khác.",
                    409);
            }

            var hasPtConflict = await dbContext.PtBookings
                .AsNoTracking()
                .AnyAsync(b =>
                    b.Id != booking.Id &&
                    b.PtId == booking.PtId &&
                    (b.Status == PtBookingStatus.Pending || b.Status == PtBookingStatus.Approved) &&
                    b.StartAt < newEndUtc &&
                    newStartUtc < b.EndAt, ct);

            if (hasPtConflict)
            {
                throw new DomainException(
                    "BOOKING_SLOT_TAKEN",
                    "Khung giờ mới đã có người đặt. Vui lòng chọn khung giờ khác.",
                    409);
            }

            var hasMemberConflict = await dbContext.PtBookings
                .AsNoTracking()
                .AnyAsync(b =>
                    b.Id != booking.Id &&
                    b.MemberId == memberId &&
                    (b.Status == PtBookingStatus.Pending || b.Status == PtBookingStatus.Approved) &&
                    b.StartAt < newEndUtc &&
                    newStartUtc < b.EndAt, ct);

            if (hasMemberConflict)
            {
                throw new DomainException(
                    "MEMBER_BOOKING_CONFLICT",
                    "Bạn đã có một buổi tập PT khác trùng khung giờ mới này.",
                    409);
            }

            var oldStartAt = booking.StartAt;
            var oldEndAt = booking.EndAt;
            var fromStatus = booking.Status;

            booking.StartAt = newStartUtc;
            booking.EndAt = newEndUtc;
            booking.Status = PtBookingStatus.Pending;
            booking.HoldSessionActive = true;
            booking.UpdatedAt = nowUtc;

            var oldLabel = $"{VietnamTime.FormatDate(oldStartAt)} {VietnamTime.FormatTime(oldStartAt)}-{VietnamTime.FormatTime(oldEndAt)}";
            var newLabel = $"{VietnamTime.FormatDate(newStartUtc)} {VietnamTime.FormatTime(newStartUtc)}-{VietnamTime.FormatTime(newEndUtc)}";

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = PtBookingStatus.Pending,
                ActorId = memberId,
                Note = $"Hội viên đổi lịch từ {oldLabel} sang {newLabel} (chờ PT duyệt lại)",
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: nameof(UserRole.Member),
                action: "BOOKING_RESCHEDULED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId,
                    ptId = booking.PtId,
                    fromStatus = fromStatus.ToString(),
                    toStatus = PtBookingStatus.Pending.ToString(),
                    oldStartAt,
                    oldEndAt,
                    newStartAt = newStartUtc,
                    newEndAt = newEndUtc
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            await TryNotifyAsync(
                booking.PtId,
                NotificationType.BookingUpdate,
                "Hội viên đề nghị dời lịch PT",
                $"Hội viên {booking.Member?.FullName ?? string.Empty} vừa đổi buổi tập sang {VietnamTime.FormatTime(newStartUtc)} ngày {VietnamTime.FormatDate(newStartUtc)} (chờ duyệt).",
                "/pt/schedule",
                ct);

            return MapBooking(
                booking,
                booking.Member?.FullName ?? string.Empty,
                booking.Pt?.FullName ?? ptProfile.User.FullName);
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
                "Khung giờ mới đã có người đặt. Vui lòng chọn khung giờ khác.",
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

    public async Task<PtBookingDto> ReportMemberNoShowAsync(
        Guid ptId,
        Guid bookingId,
        string? note,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var trimmedNote = NormalizeOptionalText(note, "NOSHOW_NOTE_TOO_LONG", "Ghi chú vắng mặt");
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
                    "Chỉ huấn luyện viên phụ trách buổi tập này mới có thể báo hội viên vắng mặt.",
                    403);
            }

            if (booking.Status != PtBookingStatus.Approved)
            {
                throw new DomainException(
                    "BOOKING_INVALID_STATUS",
                    $"Chỉ có thể báo hội viên vắng mặt khi lịch đang ở trạng thái đã duyệt (hiện tại: '{booking.Status.ToVietnameseLabel()}').",
                    409);
            }

            if (!PtBookingStateMachine.CanReportNoShow(booking.StartAt, nowUtc))
            {
                throw new DomainException(
                    "NOSHOW_TOO_EARLY",
                    "Chỉ có thể báo hội viên vắng mặt sau giờ bắt đầu ít nhất 15 phút.",
                    400);
            }

            if (nowUtc > booking.EndAt.AddHours(PtBookingStateMachine.PtCompleteWindowHours))
            {
                throw new DomainException(
                    "NOSHOW_WINDOW_EXPIRED",
                    "Đã quá thời hạn 24 giờ sau khi buổi tập kết thúc để báo vắng mặt.",
                    400);
            }

            var fromStatus = booking.Status;
            booking.Status = PtBookingStatus.MemberNoShow;
            booking.DisputeDeadlineAt = nowUtc.AddHours(PtBookingStateMachine.DisputeWindowHours);
            booking.UpdatedAt = nowUtc;

            var consumedSession = false;
            if (booking.HoldSessionActive)
            {
                var subscription = booking.Subscription ??
                    await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == booking.SubscriptionId, ct);
                ConsumeHeldSession(booking, subscription, nowUtc);
                consumedSession = true;
            }

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = PtBookingStatus.MemberNoShow,
                ActorId = ptId,
                Note = trimmedNote ?? "Huấn luyện viên báo hội viên vắng mặt (mở hạn khiếu nại 24 giờ)",
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: ptId,
                actorRole: nameof(UserRole.PT),
                action: "BOOKING_MEMBER_NOSHOW",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId = booking.MemberId,
                    ptId = booking.PtId,
                    subscriptionId = booking.SubscriptionId,
                    consumedSession,
                    disputeDeadlineAt = booking.DisputeDeadlineAt,
                    note = trimmedNote
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            await TryNotifyAsync(
                booking.MemberId,
                NotificationType.BookingUpdate,
                "Buổi tập PT được báo vắng mặt",
                $"HLV đã báo vắng mặt cho buổi tập lúc {VietnamTime.FormatTime(booking.StartAt)} ngày {VietnamTime.FormatDate(booking.StartAt)}. Bạn có 24 giờ để khiếu nại nếu có nhầm lẫn.",
                "/member/bookings",
                ct);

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

    public async Task<PtBookingDto> PtCompleteAsync(
        Guid ptId,
        Guid bookingId,
        string? note,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var trimmedNote = NormalizeOptionalText(note, "COMPLETE_NOTE_TOO_LONG", "Ghi chú hoàn thành");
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
                    "Chỉ huấn luyện viên phụ trách buổi tập này mới có thể báo hoàn thành.",
                    403);
            }

            if (booking.Status != PtBookingStatus.Approved)
            {
                throw new DomainException(
                    "BOOKING_INVALID_STATUS",
                    $"Chỉ có thể báo hoàn thành khi lịch đang ở trạng thái đã duyệt (hiện tại: '{booking.Status.ToVietnameseLabel()}').",
                    409);
            }

            if (nowUtc < booking.EndAt.ToUniversalTime())
            {
                throw new DomainException(
                    "PT_COMPLETE_TOO_EARLY",
                    "Chưa đến giờ kết thúc buổi tập nên chưa thể báo hoàn thành.",
                    400);
            }

            if (!PtBookingStateMachine.CanPtComplete(booking.EndAt, nowUtc))
            {
                throw new DomainException(
                    "PT_COMPLETE_WINDOW_EXPIRED",
                    "Đã quá thời hạn 24 giờ sau khi kết thúc buổi tập để báo hoàn thành.",
                    400);
            }

            var fromStatus = booking.Status;
            booking.Status = PtBookingStatus.PtCompletedPendingMember;
            booking.PtCompletedAt = nowUtc;
            booking.MemberConfirmDeadlineAt = nowUtc.AddHours(PtBookingStateMachine.MemberConfirmWindowHours);
            booking.UpdatedAt = nowUtc;

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = PtBookingStatus.PtCompletedPendingMember,
                ActorId = ptId,
                Note = trimmedNote ?? "Huấn luyện viên báo hoàn thành buổi tập (chờ hội viên xác nhận 24 giờ)",
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: ptId,
                actorRole: nameof(UserRole.PT),
                action: "BOOKING_PT_COMPLETED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId = booking.MemberId,
                    ptId = booking.PtId,
                    ptCompletedAt = booking.PtCompletedAt,
                    memberConfirmDeadlineAt = booking.MemberConfirmDeadlineAt,
                    note = trimmedNote
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            await TryNotifyAsync(
                booking.MemberId,
                NotificationType.BookingUpdate,
                "HLV đã báo hoàn thành buổi tập PT",
                $"Vui lòng xác nhận hoàn thành buổi tập ngày {VietnamTime.FormatDate(booking.StartAt)} trong vòng 24 giờ.",
                "/member/bookings",
                ct);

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

    public async Task<PtBookingDto> MemberConfirmAsync(
        Guid memberId,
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
                .Include(b => b.Subscription)
                .FirstOrDefaultAsync(b => b.Id == bookingId, ct)
                ?? throw new DomainException("BOOKING_NOT_FOUND", "Không tìm thấy lịch tập PT.", 404);

            if (booking.MemberId != memberId)
            {
                throw new DomainException(
                    "BOOKING_NOT_OWNER",
                    "Bạn chỉ có thể xác nhận hoàn thành buổi tập của chính mình.",
                    403);
            }

            if (!PtBookingStateMachine.CanDisputeOrConfirmCompletion(booking.Status))
            {
                throw new DomainException(
                    "BOOKING_INVALID_STATUS",
                    $"Chỉ có thể xác nhận khi lịch đang chờ hội viên xác nhận (trạng thái hiện tại: '{booking.Status.ToVietnameseLabel()}').",
                    409);
            }

            var fromStatus = booking.Status;
            booking.Status = PtBookingStatus.Completed;
            booking.UpdatedAt = nowUtc;

            var consumedSession = false;
            if (booking.HoldSessionActive)
            {
                var subscription = booking.Subscription ??
                    await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == booking.SubscriptionId, ct);
                ConsumeHeldSession(booking, subscription, nowUtc);
                consumedSession = true;
            }

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = PtBookingStatus.Completed,
                ActorId = memberId,
                Note = "Hội viên xác nhận hoàn thành buổi tập",
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: nameof(UserRole.Member),
                action: "BOOKING_MEMBER_CONFIRMED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId,
                    ptId = booking.PtId,
                    subscriptionId = booking.SubscriptionId,
                    consumedSession
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            await TryNotifyAsync(
                booking.PtId,
                NotificationType.BookingUpdate,
                "Hội viên đã xác nhận hoàn thành buổi tập",
                $"Hội viên {booking.Member?.FullName ?? string.Empty} đã xác nhận hoàn thành buổi tập lúc {VietnamTime.FormatTime(booking.StartAt)} ngày {VietnamTime.FormatDate(booking.StartAt)}.",
                "/pt/schedule",
                ct);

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

    public async Task<PtBookingDto> DisputeAsync(
        Guid memberId,
        Guid bookingId,
        string reason,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var trimmedReason = NormalizeRequiredText(
            reason,
            "DISPUTE_REASON_REQUIRED",
            "Vui lòng nhập lý do khiếu nại.",
            "DISPUTE_REASON_TOO_LONG",
            "Lý do khiếu nại");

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

            if (booking.MemberId != memberId)
            {
                throw new DomainException(
                    "BOOKING_NOT_OWNER",
                    "Bạn chỉ có thể khiếu nại lịch tập PT của chính mình.",
                    403);
            }

            if (booking.Status == PtBookingStatus.PtCompletedPendingMember)
            {
                if (!PtBookingStateMachine.CanDisputeCompletion(booking.Status, booking.MemberConfirmDeadlineAt, nowUtc))
                {
                    throw new DomainException(
                        "DISPUTE_WINDOW_EXPIRED",
                        "Đã hết thời hạn khiếu nại 24 giờ.",
                        400);
                }
            }
            else if (booking.Status == PtBookingStatus.MemberNoShow)
            {
                if (!PtBookingStateMachine.CanDisputeMemberNoShow(booking.DisputeDeadlineAt, nowUtc))
                {
                    throw new DomainException(
                        "DISPUTE_WINDOW_EXPIRED",
                        "Đã hết thời hạn khiếu nại 24 giờ.",
                        400);
                }
            }
            else
            {
                throw new DomainException(
                    "BOOKING_INVALID_STATUS",
                    $"Không thể khiếu nại lịch đang ở trạng thái '{booking.Status.ToVietnameseLabel()}'.",
                    409);
            }

            var fromStatus = booking.Status;
            booking.Status = PtBookingStatus.DisputedPendingResolution;
            booking.DisputeReason = trimmedReason;
            booking.UpdatedAt = nowUtc;

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = PtBookingStatus.DisputedPendingResolution,
                ActorId = memberId,
                Note = trimmedReason,
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: nameof(UserRole.Member),
                action: "BOOKING_DISPUTED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId,
                    ptId = booking.PtId,
                    fromStatus = fromStatus.ToString(),
                    reason = trimmedReason
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            await TryNotifyAsync(
                booking.PtId,
                NotificationType.BookingUpdate,
                "Hội viên gửi khiếu nại buổi tập PT",
                $"Buổi tập ngày {VietnamTime.FormatDate(booking.StartAt)} đang chờ quản trị viên phân xử: {trimmedReason}",
                "/pt/schedule",
                ct);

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

    public async Task<PtBookingDto> ReportPtNoShowAsync(
        Guid memberId,
        Guid bookingId,
        string reason,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var trimmedReason = NormalizeRequiredText(
            reason,
            "PT_NOSHOW_REASON_REQUIRED",
            "Vui lòng nhập lý do báo huấn luyện viên vắng mặt.",
            "PT_NOSHOW_REASON_TOO_LONG",
            "Lý do báo PT vắng mặt");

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

            if (booking.MemberId != memberId)
            {
                throw new DomainException(
                    "BOOKING_NOT_OWNER",
                    "Bạn chỉ có thể báo huấn luyện viên vắng mặt cho buổi tập của chính mình.",
                    403);
            }

            if (booking.Status != PtBookingStatus.Approved)
            {
                throw new DomainException(
                    "BOOKING_INVALID_STATUS",
                    $"Chỉ có thể báo huấn luyện viên vắng mặt khi lịch đang ở trạng thái đã duyệt (hiện tại: '{booking.Status.ToVietnameseLabel()}').",
                    409);
            }

            if (!PtBookingStateMachine.CanReportNoShow(booking.StartAt, nowUtc))
            {
                throw new DomainException(
                    "NOSHOW_TOO_EARLY",
                    "Chỉ có thể báo huấn luyện viên vắng mặt sau giờ bắt đầu ít nhất 15 phút.",
                    400);
            }

            if (nowUtc > booking.EndAt.AddHours(PtBookingStateMachine.PtCompleteWindowHours))
            {
                throw new DomainException(
                    "NOSHOW_WINDOW_EXPIRED",
                    "Đã quá thời hạn 24 giờ sau khi buổi tập kết thúc để báo vắng mặt.",
                    400);
            }

            var fromStatus = booking.Status;
            booking.Status = PtBookingStatus.PtNoShowPendingResolution;
            booking.DisputeReason = trimmedReason;
            booking.UpdatedAt = nowUtc;

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = PtBookingStatus.PtNoShowPendingResolution,
                ActorId = memberId,
                Note = trimmedReason,
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: nameof(UserRole.Member),
                action: "BOOKING_PT_NOSHOW_REPORTED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId,
                    ptId = booking.PtId,
                    reason = trimmedReason
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            await TryNotifyAsync(
                booking.PtId,
                NotificationType.BookingUpdate,
                "Hội viên báo HLV vắng mặt",
                $"Buổi tập lúc {VietnamTime.FormatTime(booking.StartAt)} ngày {VietnamTime.FormatDate(booking.StartAt)} đang chờ quản trị viên giải quyết.",
                "/pt/schedule",
                ct);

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

    public async Task<PtBookingDto> AdminResolveAsync(
        Guid adminId,
        Guid bookingId,
        AdminResolveBookingRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trimmedNote = NormalizeRequiredText(
            request.Note,
            "ADMIN_NOTE_REQUIRED",
            "Quản trị viên bắt buộc phải nhập ghi chú xử lý.",
            "ADMIN_NOTE_TOO_LONG",
            "Ghi chú xử lý");

        var normalizedOutcome = request.Outcome?.Trim();
        var isComplete = string.Equals(normalizedOutcome, OutcomeCompleteSession, StringComparison.OrdinalIgnoreCase);
        var isRefund = string.Equals(normalizedOutcome, OutcomeRefundMember, StringComparison.OrdinalIgnoreCase);
        if (!isComplete && !isRefund)
        {
            throw new DomainException(
                "ADMIN_OUTCOME_INVALID",
                "Kết quả phân xử không hợp lệ. Chỉ chấp nhận 'CompleteSession' hoặc 'RefundMember'.",
                400);
        }

        var canonicalOutcome = isComplete ? OutcomeCompleteSession : OutcomeRefundMember;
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

            if (booking.Status is not (PtBookingStatus.DisputedPendingResolution or PtBookingStatus.PtNoShowPendingResolution))
            {
                throw new DomainException(
                    "BOOKING_INVALID_STATUS",
                    $"Chỉ có thể phân xử lịch đang khiếu nại hoặc chờ xử lý PT vắng mặt (trạng thái hiện tại: '{booking.Status.ToVietnameseLabel()}').",
                    409);
            }

            if (isComplete && request.RecordPtNoShowViolation)
            {
                throw new DomainException(
                    "CONTRADICTORY_RESOLUTION",
                    "Không thể đồng thời chốt hoàn thành buổi tập (tính lương PT) và ghi nhận lỗi PT vắng mặt.",
                    400);
            }

            var fromStatus = booking.Status;
            var subscription = booking.Subscription ??
                await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == booking.SubscriptionId, ct);

            var cameFromMemberNoShow = fromStatus == PtBookingStatus.DisputedPendingResolution &&
                await dbContext.BookingStatusHistories
                    .AsNoTracking()
                    .Where(h => h.BookingId == booking.Id && h.ToStatus == PtBookingStatus.DisputedPendingResolution)
                    .OrderByDescending(h => h.CreatedAt)
                    .Select(h => h.FromStatus)
                    .FirstOrDefaultAsync(ct) == PtBookingStatus.MemberNoShow;

            var consumedSession = false;
            var refundedSession = false;

            if (isComplete)
            {
                booking.Status = PtBookingStatus.Completed;
                if (booking.HoldSessionActive)
                {
                    ConsumeHeldSession(booking, subscription, nowUtc);
                    consumedSession = true;
                }
            }
            else
            {
                booking.Status = PtBookingStatus.Cancelled;
                if (booking.HoldSessionActive)
                {
                    ReleaseHeldSession(booking, subscription, nowUtc);
                    refundedSession = true;
                }
                else if (cameFromMemberNoShow && subscription is not null)
                {
                    subscription.UsedSessions = Math.Max(0, subscription.UsedSessions - 1);
                    if (subscription.Status == SubscriptionRecordStatus.Depleted &&
                        subscription.TotalSessions.HasValue &&
                        subscription.UsedSessions < subscription.TotalSessions.Value &&
                        subscription.EndAt > nowUtc)
                    {
                        subscription.Status = SubscriptionRecordStatus.Active;
                    }
                    subscription.UpdatedAt = nowUtc;
                    refundedSession = true;
                }
            }

            booking.AdminResolutionNote = trimmedNote;
            booking.UpdatedAt = nowUtc;

            dbContext.BookingStatusHistories.Add(new BookingStatusHistory
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                FromStatus = fromStatus,
                ToStatus = booking.Status,
                ActorId = adminId,
                Note = trimmedNote,
                CreatedAt = nowUtc
            });

            await dbContext.SaveChangesAsync(ct);

            if (request.RecordPtNoShowViolation)
            {
                await RecordPtViolationAsync(booking.PtId, booking.Id, ViolationPtNoShow, trimmedNote, nowUtc, ct);
            }

            await eventLogService.LogAsync(
                actorId: adminId,
                actorRole: nameof(UserRole.Admin),
                action: "BOOKING_ADMIN_RESOLVED",
                entity: "pt_bookings",
                entityId: booking.Id.ToString(),
                metadata: new
                {
                    bookingId = booking.Id,
                    memberId = booking.MemberId,
                    ptId = booking.PtId,
                    subscriptionId = booking.SubscriptionId,
                    fromStatus = fromStatus.ToString(),
                    toStatus = booking.Status.ToString(),
                    outcome = canonicalOutcome,
                    consumedSession,
                    refundedSession,
                    recordedPtNoShowViolation = request.RecordPtNoShowViolation,
                    note = trimmedNote
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            var resolveSummary = isComplete
                ? "Quản trị viên đã xác nhận tính hoàn thành buổi tập."
                : "Quản trị viên đã hủy buổi tập và hoàn lại buổi cho hội viên.";
            await TryNotifyAsync(
                booking.MemberId,
                NotificationType.BookingUpdate,
                "Kết quả xử lý khiếu nại lịch PT",
                $"{resolveSummary} Ghi chú: {trimmedNote}",
                "/member/bookings",
                ct);
            await TryNotifyAsync(
                booking.PtId,
                NotificationType.BookingUpdate,
                "Kết quả xử lý khiếu nại lịch PT",
                $"{resolveSummary} Ghi chú: {trimmedNote}",
                "/pt/schedule",
                ct);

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

    public async Task<IReadOnlyList<PtBookingDto>> ListDisputedBookingsAsync(CancellationToken ct = default)
    {
        var bookings = await dbContext.PtBookings
            .AsNoTracking()
            .Include(b => b.Member)
            .Include(b => b.Pt)
            .Where(b =>
                b.Status == PtBookingStatus.DisputedPendingResolution ||
                b.Status == PtBookingStatus.PtNoShowPendingResolution)
            .OrderByDescending(b => b.UpdatedAt)
            .ToListAsync(ct);

        return bookings
            .Select(b => MapBooking(
                b,
                b.Member?.FullName ?? string.Empty,
                b.Pt?.FullName ?? string.Empty))
            .ToList();
    }

    private async Task TryNotifyAsync(
        Guid userId,
        NotificationType type,
        string title,
        string body,
        string deepLink,
        CancellationToken ct)
    {
        if (notificationService is null || userId == Guid.Empty)
        {
            return;
        }

        try
        {
            await notificationService.CreateAndDispatchAsync(userId, type, title, body, deepLink, dedupeKey: null, ct: ct);
        }
        catch
        {
            // Bỏ qua lỗi đẩy thông báo để không làm hỏng nghiệp vụ lịch tập đã lưu.
        }
    }

    internal static void ConsumeHeldSession(
        PtBooking booking,
        Subscription? subscription,
        DateTimeOffset nowUtc)
    {
        if (!booking.HoldSessionActive)
        {
            return;
        }

        if (subscription is not null)
        {
            subscription.HeldSessions = Math.Max(0, subscription.HeldSessions - 1);
            subscription.UsedSessions += 1;
            if (subscription.TotalSessions.HasValue &&
                subscription.UsedSessions >= subscription.TotalSessions.Value &&
                subscription.Status == SubscriptionRecordStatus.Active)
            {
                subscription.Status = SubscriptionRecordStatus.Depleted;
            }
            subscription.UpdatedAt = nowUtc;
        }

        booking.HoldSessionActive = false;
    }

    internal static void ReleaseHeldSession(
        PtBooking booking,
        Subscription? subscription,
        DateTimeOffset nowUtc)
    {
        if (!booking.HoldSessionActive)
        {
            return;
        }

        if (subscription is not null)
        {
            subscription.HeldSessions = Math.Max(0, subscription.HeldSessions - 1);
            subscription.UpdatedAt = nowUtc;
        }

        booking.HoldSessionActive = false;
    }

    private async Task RecordPtViolationAsync(
        Guid ptId,
        Guid bookingId,
        string violationType,
        string reason,
        DateTimeOffset occurredAtUtc,
        CancellationToken ct)
    {
        foreach (var recorder in _violationRecorders)
        {
            await recorder.RecordAsync(ptId, bookingId, violationType, reason, occurredAtUtc, ct);
        }
    }

    private static string? NormalizeOptionalText(string? value, string tooLongCode, string fieldLabel)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (trimmed is not null && trimmed.Length > MaxReasonLength)
        {
            throw new DomainException(
                tooLongCode,
                $"{fieldLabel} không được vượt quá {MaxReasonLength} ký tự.",
                400);
        }

        return trimmed;
    }

    private static string NormalizeRequiredText(
        string? value,
        string requiredCode,
        string requiredMessage,
        string tooLongCode,
        string fieldLabel)
    {
        var trimmed = NormalizeOptionalText(value, tooLongCode, fieldLabel);
        if (trimmed is null)
        {
            throw new DomainException(requiredCode, requiredMessage, 400);
        }

        return trimmed;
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
