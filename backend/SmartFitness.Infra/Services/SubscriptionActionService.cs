using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class SubscriptionActionService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService,
    IEnumerable<ISubscriptionFreezeHook> freezeHooks,
    IEnumerable<IPtReassignmentHook> ptReassignmentHooks,
    INotificationService? notificationService = null,
    IChatRealtimeNotifier? chatRealtimeNotifier = null) : ISubscriptionActionService
{
    public const int MinimumFreezeMonths = 3;
    public const int MaxFreezeDays = 30;
    public const int MaxReasonLength = 500;

    public async Task<FreezeActionResponse> FreezeSubscriptionAsync(
        Guid subscriptionId,
        Guid actorId,
        FreezeSubscriptionRequest request,
        CancellationToken ct = default,
        string? ipAddress = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = VietnamTime.NowUtc;
        var todayVn = VietnamTime.Today;

        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            var subscription = await dbContext.Subscriptions
                .Include(s => s.MembershipPlan)
                .Include(s => s.PtPackage)
                .FirstOrDefaultAsync(s => s.Id == subscriptionId, ct)
                ?? throw new DomainException("SUBSCRIPTION_NOT_FOUND", "Không tìm thấy gói tập.", 404);

            if (subscription.Kind != SubscriptionKind.Hv)
            {
                throw new DomainException(
                    "FREEZE_NOT_SUPPORTED_FOR_PT",
                    "Chỉ gói hội viên mới được bảo lưu.",
                    400);
            }

            if (subscription.Status == SubscriptionRecordStatus.Frozen)
            {
                throw new DomainException(
                    "SUBSCRIPTION_ALREADY_FROZEN",
                    "Gói hội viên hiện đang trong thời gian bảo lưu.",
                    409);
            }

            if (subscription.Status != SubscriptionRecordStatus.Active || subscription.EndAt <= nowUtc)
            {
                throw new DomainException(
                    "SUBSCRIPTION_NOT_ACTIVE",
                    "Chỉ gói hội viên đang hoạt động mới có thể bảo lưu.",
                    400);
            }

            if (subscription.DurationMonthsSnapshot < MinimumFreezeMonths)
            {
                throw new DomainException(
                    "FREEZE_MIN_DURATION_NOT_MET",
                    "Chỉ gói hội viên từ 3 tháng trở lên mới được bảo lưu.",
                    400);
            }

            if (subscription.FreezeUsed)
            {
                throw new DomainException(
                    "FREEZE_ALREADY_USED",
                    "Gói hội viên này đã sử dụng hết 1 lần bảo lưu.",
                    409);
            }

            if (request.StartDate < todayVn)
            {
                throw new DomainException(
                    "FREEZE_START_IN_PAST",
                    "Ngày bắt đầu bảo lưu không được ở trong quá khứ.",
                    400);
            }

            if (request.EndDate < request.StartDate)
            {
                throw new DomainException(
                    "FREEZE_DATE_RANGE_INVALID",
                    "Ngày kết thúc bảo lưu phải lớn hơn hoặc bằng ngày bắt đầu.",
                    400);
            }

            var requestedDays = (request.EndDate.DayNumber - request.StartDate.DayNumber) + 1;
            if (requestedDays < 1 || requestedDays > MaxFreezeDays)
            {
                throw new DomainException(
                    "FREEZE_DURATION_INVALID",
                    "Thời gian bảo lưu chỉ được phép từ 1 đến 30 ngày.",
                    400);
            }

            var trimmedReason = string.IsNullOrWhiteSpace(request.Reason)
                ? null
                : request.Reason.Trim();

            if (trimmedReason is not null && trimmedReason.Length > MaxReasonLength)
            {
                throw new DomainException(
                    "FREEZE_REASON_TOO_LONG",
                    "Lý do bảo lưu không được vượt quá 500 ký tự.",
                    400);
            }

            // Điểm mở rộng M4: hủy lịch PT Pending hoặc ném 409 nếu có lịch Approved trong khoảng bảo lưu.
            foreach (var hook in freezeHooks)
            {
                await hook.ValidateAndHandleBookingsOnFreezeAsync(
                    subscription.MemberId,
                    subscription.Id,
                    request.StartDate,
                    request.EndDate,
                    ct);
            }

            var freezeRecord = new FreezeRecord
            {
                Id = Guid.NewGuid(),
                SubscriptionId = subscription.Id,
                RequestedByUserId = actorId,
                StartDate = request.StartDate,
                EndDate = request.EndDate,
                ActualDays = requestedDays,
                Reason = trimmedReason,
                Status = FreezeStatus.Active,
                UnfrozenAt = null,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };

            // Bảo lưu chỉ tác động lên trạng thái gói tập, tuyệt đối tách biệt với Khóa tài khoản (M1).
            var previousEndAt = subscription.EndAt;
            subscription.Status = SubscriptionRecordStatus.Frozen;
            subscription.FreezeUsed = true;
            subscription.FrozenAt = nowUtc;
            subscription.EndAt = subscription.EndAt.AddDays(requestedDays);
            subscription.UpdatedAt = nowUtc;

            dbContext.FreezeRecords.Add(freezeRecord);
            await dbContext.SaveChangesAsync(ct);

            var actorRole = await ResolveActorRoleAsync(actorId, ct);
            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: actorRole,
                action: "SUBSCRIPTION_FROZEN",
                entity: "subscriptions",
                entityId: subscription.Id.ToString(),
                metadata: new
                {
                    subscriptionId = subscription.Id,
                    memberId = subscription.MemberId,
                    freezeRecordId = freezeRecord.Id,
                    startDate = freezeRecord.StartDate.ToString("yyyy-MM-dd"),
                    endDate = freezeRecord.EndDate.ToString("yyyy-MM-dd"),
                    plannedDays = requestedDays,
                    previousEndAt,
                    newEndAt = subscription.EndAt,
                    reason = trimmedReason
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            var planName = subscription.MembershipPlan?.Name ?? subscription.PtPackage?.Name;
            await TryNotifyAsync(
                subscription.MemberId,
                NotificationType.System,
                "Gói hội viên đã được bảo lưu",
                $"Gói {planName ?? "hội viên"} đã bảo lưu từ {freezeRecord.StartDate:dd/MM/yyyy} đến {freezeRecord.EndDate:dd/MM/yyyy}. Hạn mới: {VietnamTime.FormatDate(subscription.EndAt)}.",
                "/member/plans",
                ct);

            return new FreezeActionResponse(
                Subscription: MapSubscription(subscription, planName, null, nowUtc),
                FreezeRecord: MapFreezeRecord(freezeRecord));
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

    public async Task<FreezeActionResponse> UnfreezeSubscriptionAsync(
        Guid subscriptionId,
        Guid actorId,
        CancellationToken ct = default,
        string? ipAddress = null)
    {
        var nowUtc = VietnamTime.NowUtc;
        var todayVn = VietnamTime.Today;

        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            var subscription = await dbContext.Subscriptions
                .Include(s => s.MembershipPlan)
                .Include(s => s.PtPackage)
                .FirstOrDefaultAsync(s => s.Id == subscriptionId, ct)
                ?? throw new DomainException("SUBSCRIPTION_NOT_FOUND", "Không tìm thấy gói tập.", 404);

            if (subscription.Status != SubscriptionRecordStatus.Frozen)
            {
                throw new DomainException(
                    "SUBSCRIPTION_NOT_FROZEN",
                    "Gói hội viên hiện không ở trạng thái bảo lưu.",
                    400);
            }

            var freezeRecord = await dbContext.FreezeRecords
                .Where(f => f.SubscriptionId == subscription.Id && f.Status == FreezeStatus.Active)
                .OrderByDescending(f => f.CreatedAt)
                .FirstOrDefaultAsync(ct)
                ?? throw new DomainException(
                    "FREEZE_RECORD_NOT_FOUND",
                    "Không tìm thấy phiếu bảo lưu đang hoạt động cho gói tập này.",
                    404);

            var plannedDays = freezeRecord.ActualDays;
            var actualElapsedDays = Math.Clamp(
                todayVn.DayNumber - freezeRecord.StartDate.DayNumber,
                0,
                plannedDays);
            var rollbackDays = plannedDays - actualElapsedDays;

            var previousEndAt = subscription.EndAt;
            if (rollbackDays > 0)
            {
                subscription.EndAt = subscription.EndAt.AddDays(-rollbackDays);
            }

            freezeRecord.Status = FreezeStatus.Completed;
            freezeRecord.ActualDays = actualElapsedDays;
            freezeRecord.UnfrozenAt = nowUtc;
            freezeRecord.UpdatedAt = nowUtc;

            subscription.Status = SubscriptionRecordStatus.Active;
            subscription.FrozenAt = null;
            subscription.UpdatedAt = nowUtc;

            var unlockedChatThreads = new List<DirectChatThread>();
            if (chatRealtimeNotifier is not null)
            {
                var hasOtherFrozenHv = await dbContext.Subscriptions
                    .AsNoTracking()
                    .AnyAsync(s =>
                        s.MemberId == subscription.MemberId &&
                        s.Kind == SubscriptionKind.Hv &&
                        s.Id != subscription.Id &&
                        s.Status == SubscriptionRecordStatus.Frozen, ct);

                if (!hasOtherFrozenHv && subscription.EndAt > nowUtc)
                {
                    var frozenThreads = await dbContext.DirectChatThreads
                        .Include(t => t.Subscription)
                        .Where(t =>
                            t.MemberId == subscription.MemberId &&
                            t.IsReadOnly &&
                            t.ReadOnlyReason == DirectChatService.ReasonMembershipFrozen)
                        .ToListAsync(ct);

                    foreach (var thread in frozenThreads)
                    {
                        var ptSub = thread.Subscription;
                        var ptStillUsable = ptSub is not null &&
                            ptSub.Status == SubscriptionRecordStatus.Active &&
                            ptSub.EndAt > nowUtc &&
                            ptSub.AssignedPtId == thread.PtId &&
                            (!ptSub.TotalSessions.HasValue || ptSub.UsedSessions < ptSub.TotalSessions.Value);

                        if (ptStillUsable)
                        {
                            thread.IsReadOnly = false;
                            thread.ReadOnlyReason = null;
                            thread.UpdatedAt = nowUtc;
                            unlockedChatThreads.Add(thread);
                        }
                    }
                }
            }

            await dbContext.SaveChangesAsync(ct);

            var actorRole = await ResolveActorRoleAsync(actorId, ct);
            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: actorRole,
                action: "SUBSCRIPTION_UNFROZEN",
                entity: "subscriptions",
                entityId: subscription.Id.ToString(),
                metadata: new
                {
                    subscriptionId = subscription.Id,
                    memberId = subscription.MemberId,
                    freezeRecordId = freezeRecord.Id,
                    plannedDays,
                    actualElapsedDays,
                    rollbackDays,
                    previousEndAt,
                    newEndAt = subscription.EndAt
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            if (chatRealtimeNotifier is not null)
            {
                foreach (var thread in unlockedChatThreads)
                {
                    try
                    {
                        await chatRealtimeNotifier.NotifyThreadReadOnlyChangedAsync(thread.Id, false, null, ct);
                    }
                    catch
                    {
                        // Không làm gián đoạn nghiệp vụ mở bảo lưu nếu SignalR gặp lỗi tạm thời.
                    }
                }
            }

            var planName = subscription.MembershipPlan?.Name ?? subscription.PtPackage?.Name;
            await TryNotifyAsync(
                subscription.MemberId,
                NotificationType.System,
                "Gói hội viên đã hoạt động trở lại",
                $"Gói {planName ?? "hội viên"} đã kết thúc bảo lưu. Hạn sử dụng mới: {VietnamTime.FormatDate(subscription.EndAt)}.",
                "/member/plans",
                ct);

            return new FreezeActionResponse(
                Subscription: MapSubscription(subscription, planName, null, nowUtc),
                FreezeRecord: MapFreezeRecord(freezeRecord));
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

    public async Task<SwitchPtResponse> SwitchPtAsync(
        Guid subscriptionId,
        Guid actorId,
        SwitchPtRequest request,
        CancellationToken ct = default,
        string? ipAddress = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = VietnamTime.NowUtc;

        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            var subscription = await dbContext.Subscriptions
                .Include(s => s.PtPackage)
                .Include(s => s.MembershipPlan)
                .FirstOrDefaultAsync(s => s.Id == subscriptionId, ct)
                ?? throw new DomainException("SUBSCRIPTION_NOT_FOUND", "Không tìm thấy gói tập.", 404);

            if (subscription.Kind != SubscriptionKind.Pt)
            {
                throw new DomainException(
                    "SWITCH_PT_NOT_SUPPORTED_FOR_HV",
                    "Chỉ gói PT mới hỗ trợ đổi huấn luyện viên phụ trách.",
                    400);
            }

            if (subscription.Status != SubscriptionRecordStatus.Active || subscription.EndAt <= nowUtc)
            {
                throw new DomainException(
                    "SUBSCRIPTION_NOT_ACTIVE",
                    "Chỉ gói PT đang hoạt động mới có thể đổi huấn luyện viên.",
                    400);
            }

            var remainingSessions = subscription.TotalSessions.HasValue
                ? Math.Max(0, subscription.TotalSessions.Value - subscription.UsedSessions - subscription.HeldSessions)
                : 0;

            if (remainingSessions <= 0)
            {
                throw new DomainException(
                    "PT_NO_REMAINING_SESSIONS",
                    "Gói PT đã hết buổi khả dụng nên không thể đổi huấn luyện viên.",
                    400);
            }

            var trimmedReason = request.Reason?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedReason))
            {
                throw new DomainException(
                    "SWITCH_PT_REASON_REQUIRED",
                    "Vui lòng nhập lý do đổi huấn luyện viên phụ trách.",
                    400);
            }

            if (trimmedReason.Length > MaxReasonLength)
            {
                throw new DomainException(
                    "SWITCH_PT_REASON_TOO_LONG",
                    "Lý do đổi huấn luyện viên không được vượt quá 500 ký tự.",
                    400);
            }

            var oldPtId = subscription.AssignedPtId
                ?? throw new DomainException(
                    "ASSIGNED_PT_MISSING",
                    "Gói PT hiện chưa có huấn luyện viên phụ trách.",
                    400);

            if (request.NewPtId == Guid.Empty)
            {
                throw new DomainException(
                    "NEW_PT_REQUIRED",
                    "Vui lòng chọn huấn luyện viên mới.",
                    400);
            }

            if (request.NewPtId == oldPtId)
            {
                throw new DomainException(
                    "SWITCH_PT_SAME_PT",
                    "Huấn luyện viên mới phải khác huấn luyện viên hiện tại.",
                    400);
            }

            var newPtProfile = await dbContext.PtProfiles
                .AsNoTracking()
                .Include(pt => pt.User)
                .FirstOrDefaultAsync(pt => pt.UserId == request.NewPtId, ct)
                ?? throw new DomainException("PT_NOT_FOUND", "Không tìm thấy hồ sơ huấn luyện viên mới.", 404);

            if (!newPtProfile.IsActive ||
                newPtProfile.User is null ||
                newPtProfile.User.Role != UserRole.PT ||
                newPtProfile.User.IsLocked)
            {
                throw new DomainException(
                    "PT_NOT_AVAILABLE",
                    "Huấn luyện viên mới hiện không khả dụng.",
                    400);
            }

            var oldPtName = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == oldPtId)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync(ct);

            var reassignment = new PtReassignment
            {
                Id = Guid.NewGuid(),
                SubscriptionId = subscription.Id,
                OldPtId = oldPtId,
                NewPtId = request.NewPtId,
                EffectiveAt = nowUtc,
                Reason = trimmedReason,
                ActorId = actorId,
                CreatedAt = nowUtc
            };

            var previousSellerPtId = subscription.SellerPtId;
            var previousCommissionRate = subscription.CommissionRateSnapshot;
            var updatedCommissionRate = subscription.PtPackage is not null
                ? PricingAndSubscriptionRules.ResolveCommissionRate(newPtProfile, subscription.PtPackage)
                : subscription.CommissionRateSnapshot;

            // Khi đổi PT, hủy toàn bộ lịch tập PT chưa hoàn tất (Pending/Approved) của PT cũ trên gói này và hoàn buổi tạm giữ.
            var activeOldPtBookings = await dbContext.PtBookings
                .Where(b =>
                    b.SubscriptionId == subscription.Id &&
                    b.PtId == oldPtId &&
                    (b.Status == PtBookingStatus.Pending || b.Status == PtBookingStatus.Approved))
                .ToListAsync(ct);

            const string switchCancelNote = "Tự động hủy do đổi huấn luyện viên phụ trách";
            var cancelledBookingIds = new List<Guid>(activeOldPtBookings.Count);
            var releasedHeldCount = 0;

            foreach (var booking in activeOldPtBookings)
            {
                var fromStatus = booking.Status;
                booking.Status = PtBookingStatus.Cancelled;
                booking.CancelReason = switchCancelNote;
                booking.CancelledByUserId = actorId;
                booking.UpdatedAt = nowUtc;

                if (booking.HoldSessionActive)
                {
                    subscription.HeldSessions = Math.Max(0, subscription.HeldSessions - 1);
                    booking.HoldSessionActive = false;
                    releasedHeldCount++;
                }

                dbContext.BookingStatusHistories.Add(new BookingStatusHistory
                {
                    Id = Guid.NewGuid(),
                    BookingId = booking.Id,
                    FromStatus = fromStatus,
                    ToStatus = PtBookingStatus.Cancelled,
                    ActorId = actorId,
                    Note = switchCancelNote,
                    CreatedAt = nowUtc
                });

                cancelledBookingIds.Add(booking.Id);
            }

            // Khi đổi PT, chuyển cả quyền phụ trách buổi tập lẫn người nhận hoa hồng gói PT sang PT mới.
            subscription.AssignedPtId = request.NewPtId;
            subscription.SellerPtId = request.NewPtId;
            subscription.CommissionRateSnapshot = updatedCommissionRate;
            subscription.UpdatedAt = nowUtc;

            if (subscription.InvoiceId.HasValue)
            {
                var linkedInvoice = await dbContext.Invoices
                    .FirstOrDefaultAsync(i => i.Id == subscription.InvoiceId.Value, ct);
                if (linkedInvoice is not null)
                {
                    linkedInvoice.AssignedPtId = request.NewPtId;
                    linkedInvoice.SellerPtId = request.NewPtId;
                    linkedInvoice.UpdatedAt = nowUtc;
                }
            }

            dbContext.PtReassignments.Add(reassignment);
            await dbContext.SaveChangesAsync(ct);

            // Điểm mở rộng M7: chuyển luồng chat trực tiếp với PT cũ sang chỉ đọc.
            foreach (var hook in ptReassignmentHooks)
            {
                await hook.OnPtReassignedAsync(
                    subscription.Id,
                    subscription.MemberId,
                    oldPtId,
                    request.NewPtId,
                    ct);
            }

            var actorRole = await ResolveActorRoleAsync(actorId, ct);
            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: actorRole,
                action: "PT_REASSIGNED",
                entity: "subscriptions",
                entityId: subscription.Id.ToString(),
                metadata: new
                {
                    subscriptionId = subscription.Id,
                    memberId = subscription.MemberId,
                    reassignmentId = reassignment.Id,
                    oldPtId,
                    newPtId = request.NewPtId,
                    previousSellerPtId,
                    sellerPtId = subscription.SellerPtId,
                    previousCommissionRateSnapshot = previousCommissionRate,
                    commissionRateSnapshot = subscription.CommissionRateSnapshot,
                    cancelledBookingCount = cancelledBookingIds.Count,
                    releasedHeldCount,
                    cancelledBookingIds,
                    reason = trimmedReason
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            var planName = subscription.PtPackage?.Name ?? subscription.MembershipPlan?.Name;
            var cancelledSuffix = cancelledBookingIds.Count > 0
                ? $" Đã tự động hủy {cancelledBookingIds.Count} lịch tập chưa hoàn tất với HLV cũ và hoàn lại buổi."
                : string.Empty;
            await TryNotifyAsync(
                subscription.MemberId,
                NotificationType.System,
                "Đã thay đổi huấn luyện viên phụ trách",
                $"Gói {planName ?? "PT"} của bạn đã được chuyển sang HLV {newPtProfile.User.FullName}.{cancelledSuffix}",
                "/member/plans",
                ct);
            await TryNotifyAsync(
                request.NewPtId,
                NotificationType.System,
                "Phân công phụ trách học viên PT",
                $"Bạn vừa được phân công phụ trách gói {planName ?? "PT"} và hưởng hoa hồng gói tương ứng.",
                "/pt/members",
                ct);
            await TryNotifyAsync(
                oldPtId,
                NotificationType.System,
                "Cập nhật bàn giao học viên PT",
                $"Gói {planName ?? "PT"} trước đây của bạn đã được chuyển sang HLV {newPtProfile.User.FullName}.{cancelledSuffix}",
                "/pt/members",
                ct);

            return new SwitchPtResponse(
                Subscription: MapSubscription(subscription, planName, newPtProfile.User.FullName, nowUtc),
                Reassignment: new PtReassignmentDto(
                    Id: reassignment.Id,
                    SubscriptionId: reassignment.SubscriptionId,
                    OldPtId: reassignment.OldPtId,
                    OldPtName: oldPtName,
                    NewPtId: reassignment.NewPtId,
                    NewPtName: newPtProfile.User.FullName,
                    EffectiveAt: reassignment.EffectiveAt,
                    Reason: reassignment.Reason,
                    ActorId: reassignment.ActorId,
                    CreatedAt: reassignment.CreatedAt));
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
            // Bỏ qua lỗi thông báo phụ để không làm hỏng nghiệp vụ đã commit.
        }
    }

    private async Task<string> ResolveActorRoleAsync(Guid actorId, CancellationToken ct)
    {
        var role = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == actorId)
            .Select(u => (UserRole?)u.Role)
            .FirstOrDefaultAsync(ct);

        return role?.ToString() ?? nameof(UserRole.Staff);
    }

    private static FreezeRecordDto MapFreezeRecord(FreezeRecord record) => new(
        Id: record.Id,
        SubscriptionId: record.SubscriptionId,
        RequestedByUserId: record.RequestedByUserId,
        StartDate: record.StartDate,
        EndDate: record.EndDate,
        ActualDays: record.ActualDays,
        Reason: record.Reason,
        Status: record.Status.ToString(),
        UnfrozenAt: record.UnfrozenAt,
        CreatedAt: record.CreatedAt,
        UpdatedAt: record.UpdatedAt);

    private static SubscriptionDto MapSubscription(
        Subscription s,
        string? planName,
        string? assignedPtName,
        DateTimeOffset nowUtc)
    {
        var remainingSessions = s.TotalSessions.HasValue
            ? Math.Max(0, s.TotalSessions.Value - s.UsedSessions - s.HeldSessions)
            : (int?)null;

        var effectiveStatus = s.Status switch
        {
            SubscriptionRecordStatus.Frozen => SubscriptionRecordStatus.Frozen,
            SubscriptionRecordStatus.Expired => SubscriptionRecordStatus.Expired,
            SubscriptionRecordStatus.Depleted => SubscriptionRecordStatus.Depleted,
            _ when s.EndAt <= nowUtc => SubscriptionRecordStatus.Expired,
            _ => s.Status
        };

        return new SubscriptionDto(
            Id: s.Id,
            MemberId: s.MemberId,
            Kind: s.Kind.ToString(),
            MembershipPlanId: s.MembershipPlanId,
            PtPackageId: s.PtPackageId,
            PlanName: planName,
            InvoiceId: s.InvoiceId,
            Status: s.Status.ToString(),
            EffectiveStatus: effectiveStatus.ToString(),
            StartAt: s.StartAt,
            EndAt: s.EndAt,
            TotalSessions: s.TotalSessions,
            UsedSessions: s.UsedSessions,
            HeldSessions: s.HeldSessions,
            RemainingSessions: remainingSessions,
            AssignedPtId: s.AssignedPtId,
            AssignedPtName: assignedPtName,
            SellerPtId: s.SellerPtId,
            CommissionRateSnapshot: s.CommissionRateSnapshot,
            FreezeUsed: s.FreezeUsed,
            FrozenAt: s.FrozenAt,
            DurationMonthsSnapshot: s.DurationMonthsSnapshot,
            CreatedAt: s.CreatedAt,
            UpdatedAt: s.UpdatedAt);
    }
}
