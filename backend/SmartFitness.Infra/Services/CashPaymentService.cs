using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class CashPaymentService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService,
    INotificationService? notificationService = null) : ICashPaymentService
{
    public async Task<CashPaymentResponse> RecordCashPaymentAsync(
        Guid staffId,
        CashPaymentRequest request,
        CancellationToken ct = default,
        string? ipAddress = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (staffId == Guid.Empty)
        {
            throw new DomainException("UNAUTHORIZED", "Vui lòng đăng nhập để lập phiếu thu.", 401);
        }

        var member = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.MemberId && u.Role == UserRole.Member, ct)
            ?? throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy hội viên.", 404);

        if (member.IsLocked)
        {
            throw new DomainException(
                "MEMBER_LOCKED",
                "Tài khoản hội viên đang bị khóa. Vui lòng liên hệ quản trị viên trước khi lập phiếu thu mới.",
                403);
        }

        var staffUser = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == staffId, ct);
        var actorRole = staffUser?.Role.ToString() ?? nameof(UserRole.Staff);

        var planKind = ParsePlanKind(request.PlanKind);
        var nowUtc = VietnamTime.NowUtc;

        MembershipPlan? membershipPlan = null;
        PtPackage? ptPackage = null;
        PtProfile? assignedPtProfile = null;
        string? assignedPtName = null;
        decimal originalAmountVnd;

        if (planKind == SubscriptionKind.Hv)
        {
            if (!request.MembershipPlanId.HasValue)
            {
                throw new DomainException(
                    "MEMBERSHIP_PLAN_REQUIRED",
                    "Vui lòng chọn gói hội viên cần thu tiền.",
                    400);
            }

            membershipPlan = await dbContext.MembershipPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.MembershipPlanId.Value, ct)
                ?? throw new DomainException("PLAN_NOT_FOUND", "Không tìm thấy gói hội viên.", 404);

            if (membershipPlan.IsDiscontinued)
            {
                throw new DomainException(
                    "PLAN_DISCONTINUED",
                    "Gói hội viên này đã ngừng bán. Vui lòng chọn gói khác.",
                    400);
            }

            originalAmountVnd = membershipPlan.PriceVnd;
        }
        else
        {
            if (!request.PtPackageId.HasValue)
            {
                throw new DomainException(
                    "PT_PACKAGE_REQUIRED",
                    "Vui lòng chọn gói PT cần thu tiền.",
                    400);
            }

            if (!request.AssignedPtId.HasValue)
            {
                throw new DomainException(
                    "ASSIGNED_PT_REQUIRED",
                    "Vui lòng chọn huấn luyện viên phụ trách gói PT.",
                    400);
            }

            ptPackage = await dbContext.PtPackages
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.PtPackageId.Value, ct)
                ?? throw new DomainException("PT_PACKAGE_NOT_FOUND", "Không tìm thấy gói PT.", 404);

            if (ptPackage.IsDiscontinued)
            {
                throw new DomainException(
                    "PT_PACKAGE_DISCONTINUED",
                    "Gói PT này đã ngừng bán. Vui lòng chọn gói khác.",
                    400);
            }

            assignedPtProfile = await dbContext.PtProfiles
                .AsNoTracking()
                .Include(pt => pt.User)
                .FirstOrDefaultAsync(pt => pt.UserId == request.AssignedPtId.Value, ct);

            if (assignedPtProfile is null ||
                !assignedPtProfile.IsActive ||
                assignedPtProfile.User is null ||
                assignedPtProfile.User.Role != UserRole.PT ||
                assignedPtProfile.User.IsLocked)
            {
                throw new DomainException(
                    "PT_NOT_AVAILABLE",
                    "Huấn luyện viên được chọn hiện không khả dụng.",
                    400);
            }

            assignedPtName = assignedPtProfile.User.FullName;

            var activePtSubs = await dbContext.Subscriptions
                .AsNoTracking()
                .Where(s =>
                    s.MemberId == member.Id &&
                    s.Kind == SubscriptionKind.Pt &&
                    s.Status == SubscriptionRecordStatus.Active &&
                    s.EndAt > nowUtc)
                .ToListAsync(ct);

            foreach (var activeSub in activePtSubs)
            {
                var remaining = activeSub.TotalSessions.HasValue
                    ? Math.Max(0, activeSub.TotalSessions.Value - activeSub.UsedSessions - activeSub.HeldSessions)
                    : 0;
                PricingAndSubscriptionRules.EnsureCanPurchasePtPackage(
                    activeSub.AssignedPtId,
                    remaining,
                    assignedPtProfile.UserId);
            }

            originalAmountVnd = ptPackage.PriceVnd;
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
                    $"SELECT 1 FROM users WHERE id = {member.Id} FOR UPDATE",
                    ct);
            }

            if (planKind == SubscriptionKind.Pt && assignedPtProfile is not null)
            {
                var lockedActivePtSubs = await dbContext.Subscriptions
                    .AsNoTracking()
                    .Where(s =>
                        s.MemberId == member.Id &&
                        s.Kind == SubscriptionKind.Pt &&
                        s.Status == SubscriptionRecordStatus.Active &&
                        s.EndAt > nowUtc)
                    .ToListAsync(ct);

                foreach (var activeSub in lockedActivePtSubs)
                {
                    var remaining = activeSub.TotalSessions.HasValue
                        ? Math.Max(0, activeSub.TotalSessions.Value - activeSub.UsedSessions - activeSub.HeldSessions)
                        : 0;
                    PricingAndSubscriptionRules.EnsureCanPurchasePtPackage(
                        activeSub.AssignedPtId,
                        remaining,
                        assignedPtProfile.UserId);
                }
            }

            Promotion? promotion = null;
            var discountAmountVnd = 0m;
            var finalAmountVnd = originalAmountVnd;

            if (!string.IsNullOrWhiteSpace(request.PromotionCode))
            {
                var normalizedCode = request.PromotionCode.Trim().ToUpperInvariant();
                if (isRelational)
                {
                    await dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT 1 FROM promotions WHERE code = {normalizedCode} FOR UPDATE",
                        ct);
                }

                promotion = await dbContext.Promotions
                    .FirstOrDefaultAsync(p => p.Code == normalizedCode, ct)
                    ?? throw new DomainException(
                        "PROMOTION_NOT_FOUND",
                        "Không tìm thấy mã khuyến mãi đã nhập.",
                        404);

                var pricing = PricingAndSubscriptionRules.CalculateDiscount(originalAmountVnd, promotion, nowUtc);
                discountAmountVnd = pricing.DiscountAmountVnd;
                finalAmountVnd = pricing.FinalAmountVnd;

                await MemberVoucherHelper.ValidateMemberVoucherAsync(dbContext, promotion.Id, member.Id, ct);

                promotion.UsedCount += 1;
                promotion.UpdatedAt = nowUtc;
            }

            var cashTxnRef = await GenerateUniqueCashRefAsync(nowUtc, ct);
            var invoice = new Invoice
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                PlanKind = planKind,
                MembershipPlanId = membershipPlan?.Id,
                PtPackageId = ptPackage?.Id,
                AssignedPtId = assignedPtProfile?.UserId,
                SellerPtId = assignedPtProfile?.UserId,
                PromotionId = promotion?.Id,
                OriginalAmountVnd = originalAmountVnd,
                DiscountAmountVnd = discountAmountVnd,
                FinalAmountVnd = finalAmountVnd,
                PaymentMethod = PaymentMethod.Cash,
                Status = InvoiceStatus.Paid,
                VnpTxnRef = cashTxnRef,
                StaffId = staffId,
                QueryDrAttempts = 0,
                PaidAt = nowUtc,
                ExpiresAt = nowUtc,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };

            dbContext.Invoices.Add(invoice);

            if (promotion is not null)
            {
                await MemberVoucherHelper.MarkRedeemedIfPresentAsync(
                    dbContext,
                    promotion.Id,
                    member.Id,
                    invoice.Id,
                    nowUtc,
                    ct);
            }

            Subscription subscription;
            var commissionAmountVnd = 0m;

            if (planKind == SubscriptionKind.Hv)
            {
                var existingEnds = await dbContext.Subscriptions
                    .AsNoTracking()
                    .Where(s =>
                        s.MemberId == member.Id &&
                        s.Kind == SubscriptionKind.Hv &&
                        s.Status == SubscriptionRecordStatus.Active &&
                        s.EndAt > nowUtc)
                    .Select(s => s.EndAt)
                    .ToListAsync(ct);

                DateTimeOffset? maxActiveEndAt = existingEnds.Count > 0 ? existingEnds.Max() : null;
                subscription = SubscriptionActivationHelper.BuildHvSubscription(
                    invoice,
                    membershipPlan!,
                    maxActiveEndAt,
                    nowUtc);
            }
            else
            {
                subscription = SubscriptionActivationHelper.BuildPtSubscription(
                    invoice,
                    ptPackage!,
                    assignedPtProfile!,
                    nowUtc);

                commissionAmountVnd = SubscriptionActivationHelper.CalculateCommissionAmountVnd(
                    invoice.FinalAmountVnd,
                    subscription.CommissionRateSnapshot);
            }

            dbContext.Subscriptions.Add(subscription);
            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: staffId,
                actorRole: actorRole,
                action: "CASH_PAYMENT_RECORDED",
                entity: "invoices",
                entityId: invoice.Id.ToString(),
                metadata: new
                {
                    invoiceId = invoice.Id,
                    receiptRef = invoice.VnpTxnRef,
                    memberId = member.Id,
                    staffId,
                    planKind = invoice.PlanKind.ToString(),
                    membershipPlanId = invoice.MembershipPlanId,
                    ptPackageId = invoice.PtPackageId,
                    assignedPtId = invoice.AssignedPtId,
                    sellerPtId = invoice.SellerPtId,
                    promotionCode = promotion?.Code,
                    originalAmountVnd = invoice.OriginalAmountVnd,
                    discountAmountVnd = invoice.DiscountAmountVnd,
                    finalAmountVnd = invoice.FinalAmountVnd,
                    subscriptionId = subscription.Id,
                    subscriptionEndAt = subscription.EndAt,
                    commissionRateSnapshot = subscription.CommissionRateSnapshot,
                    commissionAmountVnd
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            var planName = membershipPlan?.Name ?? ptPackage?.Name;
            await TryNotifyAsync(
                member.Id,
                NotificationType.System,
                "Kích hoạt gói tập thành công",
                $"Quầy lễ tân đã kích hoạt gói {planName ?? "tập luyện"} (hiệu lực tới {VietnamTime.FormatDate(subscription.EndAt)}).",
                "/member/plans",
                ct);

            if (planKind == SubscriptionKind.Pt && assignedPtProfile is not null)
            {
                await TryNotifyAsync(
                    assignedPtProfile.UserId,
                    NotificationType.System,
                    "Bạn có học viên gói PT mới",
                    $"Hội viên {member.FullName} vừa đăng ký gói {planName ?? "PT"} với bạn.",
                    "/pt/members",
                    ct);
            }

            var invoiceDto = new InvoiceDto(
                Id: invoice.Id,
                MemberId: invoice.MemberId,
                PlanKind: invoice.PlanKind.ToString(),
                MembershipPlanId: invoice.MembershipPlanId,
                PtPackageId: invoice.PtPackageId,
                PlanName: planName,
                AssignedPtId: invoice.AssignedPtId,
                AssignedPtName: assignedPtName,
                SellerPtId: invoice.SellerPtId,
                PromotionId: invoice.PromotionId,
                PromotionCode: promotion?.Code,
                OriginalAmountVnd: invoice.OriginalAmountVnd,
                DiscountAmountVnd: invoice.DiscountAmountVnd,
                FinalAmountVnd: invoice.FinalAmountVnd,
                PaymentMethod: invoice.PaymentMethod.ToString(),
                Status: invoice.Status.ToString(),
                VnpTxnRef: invoice.VnpTxnRef,
                VnpTransactionNo: invoice.VnpTransactionNo,
                VnpResponseCode: invoice.VnpResponseCode,
                StaffId: invoice.StaffId,
                QueryDrAttempts: invoice.QueryDrAttempts,
                LastQueryDrAt: invoice.LastQueryDrAt,
                PaidAt: invoice.PaidAt,
                ExpiresAt: invoice.ExpiresAt,
                CreatedAt: invoice.CreatedAt,
                UpdatedAt: invoice.UpdatedAt);

            var subscriptionDto = MapSubscription(subscription, planName, assignedPtName, nowUtc);
            return new CashPaymentResponse(invoiceDto, subscriptionDto, commissionAmountVnd);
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

    public async Task<DailyReconciliationDto> GetDailyReconciliationAsync(
        DateOnly date,
        Guid? staffId = null,
        CancellationToken ct = default)
    {
        var dayStartLocalDateTime = date.ToDateTime(TimeOnly.MinValue);
        var vnOffset = VietnamTime.TimeZone.GetUtcOffset(dayStartLocalDateTime);
        var startUtc = new DateTimeOffset(dayStartLocalDateTime, vnOffset).ToUniversalTime();
        var endUtc = startUtc.AddDays(1);

        var query = dbContext.Invoices
            .AsNoTracking()
            .Include(i => i.Member)
            .Include(i => i.MembershipPlan)
            .Include(i => i.PtPackage)
            .Where(i =>
                i.PaymentMethod == PaymentMethod.Cash &&
                i.Status == InvoiceStatus.Paid &&
                i.PaidAt != null &&
                i.PaidAt >= startUtc &&
                i.PaidAt < endUtc);

        if (staffId.HasValue)
        {
            query = query.Where(i => i.StaffId == staffId.Value);
        }

        var invoices = await query
            .OrderByDescending(i => i.PaidAt)
            .ThenByDescending(i => i.CreatedAt)
            .ToListAsync(ct);

        var staffIds = invoices
            .Where(i => i.StaffId.HasValue)
            .Select(i => i.StaffId!.Value)
            .Distinct()
            .ToList();

        var staffNameMap = staffIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await dbContext.Users
                .AsNoTracking()
                .Where(u => staffIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var receipts = invoices
            .Select(i =>
            {
                var staffName = i.StaffId.HasValue && staffNameMap.TryGetValue(i.StaffId.Value, out var name)
                    ? name
                    : "Không xác định";

                var memberName = i.Member?.FullName ?? "Hội viên";
                var planName = i.MembershipPlan?.Name ?? i.PtPackage?.Name;

                return new DailyReconciliationReceiptDto(
                    InvoiceId: i.Id,
                    VnpTxnRef: i.VnpTxnRef,
                    MemberId: i.MemberId,
                    MemberName: memberName,
                    PlanKind: i.PlanKind.ToString(),
                    PlanName: planName,
                    OriginalAmountVnd: i.OriginalAmountVnd,
                    DiscountAmountVnd: i.DiscountAmountVnd,
                    FinalAmountVnd: i.FinalAmountVnd,
                    StaffId: i.StaffId,
                    StaffName: staffName,
                    PaidAt: i.PaidAt!.Value);
            })
            .ToList();

        var breakdown = receipts
            .GroupBy(r => new { r.StaffId, r.StaffName })
            .Select(g => new DailyReconciliationStaffBreakdownDto(
                StaffId: g.Key.StaffId,
                StaffName: g.Key.StaffName,
                ReceiptCount: g.Count(),
                TotalCashVnd: g.Sum(x => x.FinalAmountVnd)))
            .OrderByDescending(b => b.TotalCashVnd)
            .ThenBy(b => b.StaffName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new DailyReconciliationDto(
            Date: date,
            FilterStaffId: staffId,
            TotalCount: receipts.Count,
            TotalCashVnd: receipts.Sum(r => r.FinalAmountVnd),
            StaffBreakdown: breakdown,
            Receipts: receipts);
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
            // Không để lỗi gửi thông báo phụ làm hỏng giao dịch thu tiền đã commit.
        }
    }

    private async Task<string> GenerateUniqueCashRefAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        var vnTime = VietnamTime.ToVietnamTime(nowUtc);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
            var candidate = $"CASH-{vnTime:yyMMddHHmmss}{suffix}";
            var exists = await dbContext.Invoices.AnyAsync(i => i.VnpTxnRef == candidate, ct);
            if (!exists)
            {
                return candidate;
            }
        }

        return $"CASH-{Guid.NewGuid():N}"[..36].ToUpperInvariant();
    }

    private static SubscriptionKind ParsePlanKind(string raw)
    {
        if (Enum.TryParse<SubscriptionKind>(raw?.Trim(), ignoreCase: true, out var kind))
        {
            return kind;
        }

        throw new DomainException(
            "INVALID_PLAN_KIND",
            "Loại gói không hợp lệ. Chỉ chấp nhận Hv hoặc Pt.",
            400);
    }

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
