using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Payroll;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class PayrollService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService) : IPayrollService
{
    public const int MaxDescriptionLength = 500;

    public async Task<IReadOnlyList<PayrollPeriodDto>> GenerateMonthlyPayrollAsync(
        string yearMonth,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var (startUtc, endUtc) = PtViolationRules.ParseYearMonth(yearMonth);
        var normalizedMonth = yearMonth.Trim();
        var nowUtc = VietnamTime.NowUtc;

        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            var ptProfiles = await dbContext.PtProfiles
                .AsNoTracking()
                .Include(p => p.User)
                .Where(p => p.User != null && p.User.Role == UserRole.PT)
                .OrderBy(p => p.User!.FullName)
                .ToListAsync(ct);

            var existingPeriods = await dbContext.PayrollPeriods
                .Include(p => p.Lines)
                .Where(p => p.YearMonth == normalizedMonth)
                .ToDictionaryAsync(p => p.PtId, ct);

            // Tải toàn bộ buổi tập đủ điều kiện trong tháng Việt Nam [startUtc, endUtc).
            var payableBookings = await dbContext.PtBookings
                .AsNoTracking()
                .Include(b => b.Member)
                .Where(b =>
                    b.StartAt >= startUtc &&
                    b.StartAt < endUtc &&
                    (b.Status == PtBookingStatus.Completed ||
                     b.Status == PtBookingStatus.LateCancelled ||
                     (b.Status == PtBookingStatus.MemberNoShow &&
                      (!b.DisputeDeadlineAt.HasValue || b.DisputeDeadlineAt.Value <= nowUtc))))
                .OrderBy(b => b.StartAt)
                .ToListAsync(ct);

            var bookingsByPt = payableBookings
                .GroupBy(b => b.PtId)
                .ToDictionary(g => g.Key, g => g.ToList());

            // Hoa hồng gói PT tính theo SellerPtId và CommissionRateSnapshot hiện tại trên Subscription
            // (khi đổi PT phụ trách, hoa hồng được cập nhật chuyển sang PT mới) trên số tiền thực thu Paid.
            var paidPtInvoices = await dbContext.Invoices
                .AsNoTracking()
                .Include(i => i.Member)
                .Include(i => i.PtPackage)
                .Where(i =>
                    i.Status == InvoiceStatus.Paid &&
                    i.PlanKind == SubscriptionKind.Pt &&
                    i.PaidAt.HasValue &&
                    i.PaidAt.Value >= startUtc &&
                    i.PaidAt.Value < endUtc)
                .OrderBy(i => i.PaidAt)
                .ToListAsync(ct);

            var paidInvoiceIds = paidPtInvoices.Select(i => i.Id).ToList();
            var subscriptionsByInvoice = paidInvoiceIds.Count == 0
                ? new Dictionary<Guid, List<Subscription>>()
                : (await dbContext.Subscriptions
                    .AsNoTracking()
                    .Where(s => s.InvoiceId.HasValue && paidInvoiceIds.Contains(s.InvoiceId.Value) && s.SellerPtId.HasValue)
                    .ToListAsync(ct))
                    .GroupBy(s => s.InvoiceId!.Value)
                    .ToDictionary(g => g.Key, g => g.ToList());

            var commissionItemsBySeller = new Dictionary<Guid, List<(Invoice Invoice, Subscription Sub, decimal AmountVnd)>>();
            foreach (var invoice in paidPtInvoices)
            {
                if (!subscriptionsByInvoice.TryGetValue(invoice.Id, out var subs))
                {
                    continue;
                }

                foreach (var sub in subs)
                {
                    if (!sub.SellerPtId.HasValue)
                    {
                        continue;
                    }

                    var sellerId = sub.SellerPtId.Value;
                    var commissionAmount = Math.Round(
                        invoice.FinalAmountVnd * sub.CommissionRateSnapshot / 100m,
                        0,
                        MidpointRounding.AwayFromZero);

                    if (!commissionItemsBySeller.TryGetValue(sellerId, out var list))
                    {
                        list = [];
                        commissionItemsBySeller[sellerId] = list;
                    }

                    list.Add((invoice, sub, commissionAmount));
                }
            }

            var refreshedCount = 0;
            var skippedLockedCount = 0;

            foreach (var pt in ptProfiles)
            {
                var isInactiveOrLocked = !pt.IsActive || (pt.User?.IsLocked ?? false);
                var hasBookings = bookingsByPt.TryGetValue(pt.UserId, out var foundBookings) && foundBookings.Count > 0;
                var hasCommissions = commissionItemsBySeller.TryGetValue(pt.UserId, out var foundCommissions) && foundCommissions.Count > 0;

                if (existingPeriods.TryGetValue(pt.UserId, out var period))
                {
                    // BR-21: Kỳ lương đã chốt là bất biến — tuyệt đối không tính lại hay ghi đè!
                    if (period.Status == PayrollPeriodStatus.Locked)
                    {
                        skippedLockedCount++;
                        continue;
                    }

                    var staleLines = period.Lines
                        .Where(l => l.Kind != PayrollLineKind.Adjustment)
                        .ToList();
                    if (staleLines.Count > 0)
                    {
                        dbContext.PayrollLines.RemoveRange(staleLines);
                    }
                }
                else
                {
                    // PT đã ngưng hoạt động hoặc bị khóa tài khoản và không phát sinh buổi dạy/hoa hồng trong kỳ thì bỏ qua.
                    if (isInactiveOrLocked && !hasBookings && !hasCommissions)
                    {
                        continue;
                    }

                    period = new PayrollPeriod
                    {
                        Id = Guid.NewGuid(),
                        PtId = pt.UserId,
                        YearMonth = normalizedMonth,
                        Status = PayrollPeriodStatus.Draft,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc
                    };
                    dbContext.PayrollPeriods.Add(period);
                }

                var preservedAdjustmentSum = period.Lines
                    .Where(l => l.Kind == PayrollLineKind.Adjustment)
                    .Sum(l => l.AmountVnd);

                var ptBookings = hasBookings ? foundBookings! : [];

                var sessionPaySum = 0m;
                foreach (var booking in ptBookings)
                {
                    // BR-20: Luôn dùng đơn giá snapshot tại thời điểm đặt (SessionRateSnapshotVnd).
                    var sessionRate = booking.SessionRateSnapshotVnd;
                    sessionPaySum += sessionRate;

                    var memberName = booking.Member?.FullName ?? "Hội viên";
                    var description = TruncateDescription(
                        $"Buổi tập PT {VietnamTime.FormatDate(booking.StartAt)} {VietnamTime.FormatTime(booking.StartAt)} - {memberName} ({booking.Status.ToVietnameseLabel()})");

                    dbContext.PayrollLines.Add(new PayrollLine
                    {
                        Id = Guid.NewGuid(),
                        PayrollPeriodId = period.Id,
                        Kind = PayrollLineKind.Session,
                        BookingId = booking.Id,
                        InvoiceId = null,
                        AmountVnd = sessionRate,
                        Description = description,
                        CreatedAt = nowUtc
                    });
                }

                var ptCommissions = hasCommissions ? foundCommissions! : [];

                var commissionSum = 0m;
                foreach (var (invoice, sub, amount) in ptCommissions)
                {
                    commissionSum += amount;

                    var pkgName = invoice.PtPackage?.Name ?? "Gói PT";
                    var memberName = invoice.Member?.FullName ?? "Hội viên";
                    var description = TruncateDescription(
                        $"Hoa hồng {sub.CommissionRateSnapshot:0.##}% bán {pkgName} - {memberName} (thực thu {VietnamTime.FormatVnd(invoice.FinalAmountVnd)})");

                    dbContext.PayrollLines.Add(new PayrollLine
                    {
                        Id = Guid.NewGuid(),
                        PayrollPeriodId = period.Id,
                        Kind = PayrollLineKind.Commission,
                        BookingId = null,
                        InvoiceId = invoice.Id,
                        AmountVnd = amount,
                        Description = description,
                        CreatedAt = nowUtc
                    });
                }

                period.BaseSalaryVnd = isInactiveOrLocked ? 0m : pt.BaseSalaryVnd;
                period.PayableSessionsCount = ptBookings.Count;
                period.SessionPayVnd = sessionPaySum;
                period.CommissionVnd = commissionSum;
                period.AdjustmentVnd = preservedAdjustmentSum;
                period.TotalVnd = Math.Max(0m, period.BaseSalaryVnd + period.SessionPayVnd + period.CommissionVnd + period.AdjustmentVnd);
                period.UpdatedAt = nowUtc;

                refreshedCount++;
            }

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: nameof(UserRole.Admin),
                action: "PAYROLL_GENERATED",
                entity: "payroll_periods",
                entityId: normalizedMonth,
                metadata: new
                {
                    yearMonth = normalizedMonth,
                    totalPtProfiles = ptProfiles.Count,
                    refreshedCount,
                    skippedLockedCount
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            return await ListPayrollPeriodsAsync(normalizedMonth, ptId: null, ct);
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

    public async Task<PayrollPeriodDto> LockPayrollPeriodAsync(
        Guid periodId,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            if (isRelational)
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM payroll_periods WHERE id = {periodId} FOR UPDATE",
                    ct);
            }

            var period = await dbContext.PayrollPeriods
                .Include(p => p.Pt)
                .Include(p => p.Lines)
                .FirstOrDefaultAsync(p => p.Id == periodId, ct)
                ?? throw new DomainException("PAYROLL_PERIOD_NOT_FOUND", "Không tìm thấy kỳ lương.", 404);

            if (period.Status == PayrollPeriodStatus.Locked)
            {
                throw new DomainException(
                    "PAYROLL_PERIOD_ALREADY_LOCKED",
                    "Kỳ lương này đã được chốt trước đó và không thể thay đổi.",
                    409);
            }

            var nowUtc = VietnamTime.NowUtc;
            period.Status = PayrollPeriodStatus.Locked;
            period.LockedAt = nowUtc;
            period.LockedByUserId = actorId;
            period.UpdatedAt = nowUtc;

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: nameof(UserRole.Admin),
                action: "PAYROLL_PERIOD_LOCKED",
                entity: "payroll_periods",
                entityId: period.Id.ToString(),
                metadata: new
                {
                    periodId = period.Id,
                    ptId = period.PtId,
                    yearMonth = period.YearMonth,
                    totalVnd = period.TotalVnd,
                    lockedAt = nowUtc
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            return MapPeriod(period);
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

    public async Task<PayrollPeriodDto> AddCarryoverAdjustmentAsync(
        AddAdjustmentRequest request,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.PtId == Guid.Empty)
        {
            throw new DomainException("PT_ID_REQUIRED", "Vui lòng chọn huấn luyện viên.", 400);
        }

        PtViolationRules.ParseYearMonth(request.TargetYearMonth);
        var normalizedMonth = request.TargetYearMonth.Trim();

        var trimmedDescription = request.Description?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedDescription))
        {
            throw new DomainException(
                "ADJUSTMENT_DESCRIPTION_REQUIRED",
                "Bắt buộc phải nhập nội dung/lý do điều chỉnh bù trừ.",
                400);
        }

        if (trimmedDescription.Length > MaxDescriptionLength)
        {
            throw new DomainException(
                "ADJUSTMENT_DESCRIPTION_TOO_LONG",
                $"Nội dung điều chỉnh không được vượt quá {MaxDescriptionLength} ký tự.",
                400);
        }

        var roundedAmount = Math.Round(request.AmountVnd, 0, MidpointRounding.AwayFromZero);
        if (roundedAmount == 0m)
        {
            throw new DomainException(
                "ADJUSTMENT_AMOUNT_ZERO",
                "Số tiền điều chỉnh bù trừ phải khác 0 VNĐ.",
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
                    $"SELECT 1 FROM pt_profiles WHERE user_id = {request.PtId} FOR UPDATE",
                    ct);
            }

            var ptProfile = await dbContext.PtProfiles
                .AsNoTracking()
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.UserId == request.PtId, ct)
                ?? throw new DomainException("PT_NOT_FOUND", "Không tìm thấy hồ sơ huấn luyện viên.", 404);

            if (isRelational)
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM payroll_periods WHERE pt_id = {request.PtId} AND year_month = {normalizedMonth} FOR UPDATE",
                    ct);
            }

            var period = await dbContext.PayrollPeriods
                .Include(p => p.Lines)
                .FirstOrDefaultAsync(p => p.PtId == request.PtId && p.YearMonth == normalizedMonth, ct);

            if (period is not null && period.Status == PayrollPeriodStatus.Locked)
            {
                throw new DomainException(
                    "PAYROLL_PERIOD_LOCKED",
                    "Kỳ lương đã chốt và bất biến. Vui lòng ghi dòng bù trừ vào kỳ lương kế tiếp chưa chốt.",
                    409);
            }

            var nowUtc = VietnamTime.NowUtc;
            var isInactiveOrLocked = !ptProfile.IsActive || (ptProfile.User?.IsLocked ?? false);
            var effectiveBaseSalary = isInactiveOrLocked ? 0m : ptProfile.BaseSalaryVnd;
            var existingAdjustmentSum = 0m;

            if (period is null)
            {
                period = new PayrollPeriod
                {
                    Id = Guid.NewGuid(),
                    PtId = request.PtId,
                    YearMonth = normalizedMonth,
                    BaseSalaryVnd = effectiveBaseSalary,
                    PayableSessionsCount = 0,
                    SessionPayVnd = 0m,
                    CommissionVnd = 0m,
                    AdjustmentVnd = 0m,
                    TotalVnd = effectiveBaseSalary,
                    Status = PayrollPeriodStatus.Draft,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc
                };
                dbContext.PayrollPeriods.Add(period);
            }
            else
            {
                existingAdjustmentSum = period.Lines
                    .Where(l => l.Kind == PayrollLineKind.Adjustment)
                    .Sum(l => l.AmountVnd);
            }

            var projectedTotal = period.BaseSalaryVnd + period.SessionPayVnd + period.CommissionVnd + existingAdjustmentSum + roundedAmount;
            if (projectedTotal < 0m)
            {
                throw new DomainException(
                    "ADJUSTMENT_EXCEEDS_TOTAL",
                    "Khoản khấu trừ vượt quá tổng lương thực nhận của kỳ lương này (tổng lương không thể âm).",
                    400);
            }

            var line = new PayrollLine
            {
                Id = Guid.NewGuid(),
                PayrollPeriodId = period.Id,
                Kind = PayrollLineKind.Adjustment,
                BookingId = null,
                InvoiceId = null,
                AmountVnd = roundedAmount,
                Description = trimmedDescription,
                CreatedAt = nowUtc
            };
            dbContext.PayrollLines.Add(line);

            period.AdjustmentVnd = existingAdjustmentSum + roundedAmount;
            period.TotalVnd = projectedTotal;
            period.UpdatedAt = nowUtc;

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: nameof(UserRole.Admin),
                action: "PAYROLL_ADJUSTMENT_ADDED",
                entity: "payroll_lines",
                entityId: line.Id.ToString(),
                metadata: new
                {
                    lineId = line.Id,
                    payrollPeriodId = period.Id,
                    ptId = period.PtId,
                    targetYearMonth = normalizedMonth,
                    amountVnd = roundedAmount,
                    description = trimmedDescription,
                    newTotalVnd = period.TotalVnd
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            var reloaded = await dbContext.PayrollPeriods
                .AsNoTracking()
                .Include(p => p.Pt)
                .Include(p => p.Lines)
                .FirstAsync(p => p.Id == period.Id, ct);

            return MapPeriod(reloaded);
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

    public async Task<IReadOnlyList<PayrollPeriodDto>> ListPayrollPeriodsAsync(
        string? yearMonth = null,
        Guid? ptId = null,
        CancellationToken ct = default)
    {
        var query = dbContext.PayrollPeriods
            .AsNoTracking()
            .Include(p => p.Pt)
            .Include(p => p.Lines)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(yearMonth))
        {
            PtViolationRules.ParseYearMonth(yearMonth);
            var normalizedMonth = yearMonth.Trim();
            query = query.Where(p => p.YearMonth == normalizedMonth);
        }

        if (ptId.HasValue && ptId.Value != Guid.Empty)
        {
            query = query.Where(p => p.PtId == ptId.Value);
        }

        var periods = await query
            .OrderByDescending(p => p.YearMonth)
            .ThenBy(p => p.Pt != null ? p.Pt.FullName : string.Empty)
            .ToListAsync(ct);

        return periods.Select(MapPeriod).ToList();
    }

    private static string TruncateDescription(string text) =>
        text.Length <= MaxDescriptionLength ? text : text[..MaxDescriptionLength];

    private static PayrollPeriodDto MapPeriod(PayrollPeriod period)
    {
        var lines = period.Lines
            .OrderBy(l => l.Kind)
            .ThenBy(l => l.CreatedAt)
            .Select(l => new PayrollLineDto(
                Id: l.Id,
                Kind: l.Kind.ToString(),
                KindLabel: l.Kind.ToVietnameseLabel(),
                BookingId: l.BookingId,
                InvoiceId: l.InvoiceId,
                AmountVnd: l.AmountVnd,
                Description: l.Description,
                CreatedAt: l.CreatedAt))
            .ToList();

        return new PayrollPeriodDto(
            Id: period.Id,
            PtId: period.PtId,
            PtName: period.Pt?.FullName ?? string.Empty,
            PtEmail: period.Pt?.Email,
            YearMonth: period.YearMonth,
            BaseSalaryVnd: period.BaseSalaryVnd,
            PayableSessionsCount: period.PayableSessionsCount,
            SessionPayVnd: period.SessionPayVnd,
            CommissionVnd: period.CommissionVnd,
            AdjustmentVnd: period.AdjustmentVnd,
            TotalVnd: period.TotalVnd,
            Status: period.Status.ToString(),
            StatusLabel: period.Status.ToVietnameseLabel(),
            LockedAt: period.LockedAt,
            LockedByUserId: period.LockedByUserId,
            CreatedAt: period.CreatedAt,
            UpdatedAt: period.UpdatedAt,
            Lines: lines);
    }
}
