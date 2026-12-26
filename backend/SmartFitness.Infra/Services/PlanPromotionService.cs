using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class PlanPromotionService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService,
    INotificationService? notificationService = null) : IPlanPromotionService
{
    public async Task<IReadOnlyList<MembershipPlanDto>> ListMembershipPlansAsync(
        bool includeDiscontinued,
        CancellationToken ct = default)
    {
        var query = dbContext.MembershipPlans.AsNoTracking();
        if (!includeDiscontinued)
        {
            query = query.Where(p => !p.IsDiscontinued);
        }

        var rows = await query
            .OrderBy(p => p.IsDiscontinued)
            .ThenBy(p => p.PriceVnd)
            .ThenBy(p => p.Name)
            .ToListAsync(ct);

        return rows.Select(MapPlan).ToList();
    }

    public async Task<MembershipPlanDto> CreateMembershipPlanAsync(
        CreateMembershipPlanRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var name = ValidateName(request.Name, "INVALID_PLAN_NAME", "Vui lòng nhập tên gói hội viên.");
        var description = NormalizeDescription(request.Description);
        ValidatePositiveInt(request.DurationDays, "INVALID_DURATION", "Số ngày hiệu lực phải lớn hơn 0.");
        ValidateNonNegativeInt(request.DurationMonths, "INVALID_DURATION", "Số tháng gói không được âm.");
        ValidateNonNegativePrice(request.PriceVnd);

        var nowUtc = VietnamTime.NowUtc;
        var plan = new MembershipPlan
        {
            Id = Guid.NewGuid(),
            Name = name,
            Description = description,
            DurationDays = request.DurationDays,
            DurationMonths = request.DurationMonths,
            PriceVnd = RoundVnd(request.PriceVnd),
            IsDiscontinued = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.MembershipPlans.Add(plan);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "MEMBERSHIP_PLAN_CREATED",
            entity: "MembershipPlan",
            entityId: plan.Id.ToString(),
            metadata: new
            {
                name = plan.Name,
                durationDays = plan.DurationDays,
                durationMonths = plan.DurationMonths,
                priceVnd = plan.PriceVnd
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapPlan(plan);
    }

    public async Task<MembershipPlanDto> UpdateMembershipPlanAsync(
        Guid id,
        UpdateMembershipPlanRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var plan = await dbContext.MembershipPlans.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (plan is null)
        {
            throw new DomainException("PLAN_NOT_FOUND", "Không tìm thấy gói hội viên.", 404);
        }

        if (request.Name is not null)
        {
            plan.Name = ValidateName(request.Name, "INVALID_PLAN_NAME", "Vui lòng nhập tên gói hội viên.");
        }

        if (request.Description is not null)
        {
            plan.Description = NormalizeDescription(request.Description);
        }

        if (request.DurationDays.HasValue)
        {
            ValidatePositiveInt(request.DurationDays.Value, "INVALID_DURATION", "Số ngày hiệu lực phải lớn hơn 0.");
            plan.DurationDays = request.DurationDays.Value;
        }

        if (request.DurationMonths.HasValue)
        {
            ValidateNonNegativeInt(request.DurationMonths.Value, "INVALID_DURATION", "Số tháng gói không được âm.");
            plan.DurationMonths = request.DurationMonths.Value;
        }

        if (request.PriceVnd.HasValue)
        {
            ValidateNonNegativePrice(request.PriceVnd.Value);
            plan.PriceVnd = RoundVnd(request.PriceVnd.Value);
        }

        plan.UpdatedAt = VietnamTime.NowUtc;
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "MEMBERSHIP_PLAN_UPDATED",
            entity: "MembershipPlan",
            entityId: plan.Id.ToString(),
            metadata: new
            {
                name = plan.Name,
                durationDays = plan.DurationDays,
                durationMonths = plan.DurationMonths,
                priceVnd = plan.PriceVnd,
                isDiscontinued = plan.IsDiscontinued
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapPlan(plan);
    }

    public async Task<MembershipPlanDto> DiscontinueMembershipPlanAsync(
        Guid id,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var plan = await dbContext.MembershipPlans.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (plan is null)
        {
            throw new DomainException("PLAN_NOT_FOUND", "Không tìm thấy gói hội viên.", 404);
        }

        if (!plan.IsDiscontinued)
        {
            var nowUtc = VietnamTime.NowUtc;
            plan.IsDiscontinued = true;
            plan.DiscontinuedAt = nowUtc;
            plan.UpdatedAt = nowUtc;
            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: nameof(UserRole.Admin),
                action: "MEMBERSHIP_PLAN_DISCONTINUED",
                entity: "MembershipPlan",
                entityId: plan.Id.ToString(),
                metadata: new
                {
                    name = plan.Name,
                    discontinuedAt = nowUtc
                },
                ipAddress: ipAddress,
                ct: ct);
        }

        return MapPlan(plan);
    }

    public async Task<IReadOnlyList<PtPackageDto>> ListPtPackagesAsync(
        bool includeDiscontinued,
        CancellationToken ct = default)
    {
        var query = dbContext.PtPackages.AsNoTracking();
        if (!includeDiscontinued)
        {
            query = query.Where(p => !p.IsDiscontinued);
        }

        var rows = await query
            .OrderBy(p => p.IsDiscontinued)
            .ThenBy(p => p.PriceVnd)
            .ThenBy(p => p.Name)
            .ToListAsync(ct);

        return rows.Select(MapPtPackage).ToList();
    }

    public async Task<PtPackageDto> CreatePtPackageAsync(
        CreatePtPackageRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var name = ValidateName(request.Name, "INVALID_PACKAGE_NAME", "Vui lòng nhập tên gói PT.");
        var description = NormalizeDescription(request.Description);
        ValidatePositiveInt(request.TotalSessions, "INVALID_TOTAL_SESSIONS", "Số buổi tập phải lớn hơn 0.");
        ValidatePositiveInt(request.ValidityDays, "INVALID_VALIDITY_DAYS", "Số ngày hiệu lực phải lớn hơn 0.");
        ValidateNonNegativePrice(request.PriceVnd);

        decimal? commissionOverride = null;
        if (request.CommissionPercentOverride.HasValue)
        {
            ValidateCommissionOverride(request.CommissionPercentOverride.Value);
            commissionOverride = Math.Round(request.CommissionPercentOverride.Value, 2, MidpointRounding.AwayFromZero);
        }

        var nowUtc = VietnamTime.NowUtc;
        var package = new PtPackage
        {
            Id = Guid.NewGuid(),
            Name = name,
            Description = description,
            TotalSessions = request.TotalSessions,
            ValidityDays = request.ValidityDays,
            PriceVnd = RoundVnd(request.PriceVnd),
            CommissionPercentOverride = commissionOverride,
            IsDiscontinued = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.PtPackages.Add(package);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "PT_PACKAGE_CREATED",
            entity: "PtPackage",
            entityId: package.Id.ToString(),
            metadata: new
            {
                name = package.Name,
                totalSessions = package.TotalSessions,
                validityDays = package.ValidityDays,
                priceVnd = package.PriceVnd,
                commissionPercentOverride = package.CommissionPercentOverride
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapPtPackage(package);
    }

    public async Task<PtPackageDto> UpdatePtPackageAsync(
        Guid id,
        UpdatePtPackageRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var package = await dbContext.PtPackages.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (package is null)
        {
            throw new DomainException("PT_PACKAGE_NOT_FOUND", "Không tìm thấy gói PT.", 404);
        }

        if (request.Name is not null)
        {
            package.Name = ValidateName(request.Name, "INVALID_PACKAGE_NAME", "Vui lòng nhập tên gói PT.");
        }

        if (request.Description is not null)
        {
            package.Description = NormalizeDescription(request.Description);
        }

        if (request.TotalSessions.HasValue)
        {
            ValidatePositiveInt(request.TotalSessions.Value, "INVALID_TOTAL_SESSIONS", "Số buổi tập phải lớn hơn 0.");
            package.TotalSessions = request.TotalSessions.Value;
        }

        if (request.ValidityDays.HasValue)
        {
            ValidatePositiveInt(request.ValidityDays.Value, "INVALID_VALIDITY_DAYS", "Số ngày hiệu lực phải lớn hơn 0.");
            package.ValidityDays = request.ValidityDays.Value;
        }

        if (request.PriceVnd.HasValue)
        {
            ValidateNonNegativePrice(request.PriceVnd.Value);
            package.PriceVnd = RoundVnd(request.PriceVnd.Value);
        }

        if (request.ClearCommissionOverride)
        {
            package.CommissionPercentOverride = null;
        }
        else if (request.CommissionPercentOverride.HasValue)
        {
            ValidateCommissionOverride(request.CommissionPercentOverride.Value);
            package.CommissionPercentOverride = Math.Round(
                request.CommissionPercentOverride.Value,
                2,
                MidpointRounding.AwayFromZero);
        }

        package.UpdatedAt = VietnamTime.NowUtc;
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "PT_PACKAGE_UPDATED",
            entity: "PtPackage",
            entityId: package.Id.ToString(),
            metadata: new
            {
                name = package.Name,
                totalSessions = package.TotalSessions,
                validityDays = package.ValidityDays,
                priceVnd = package.PriceVnd,
                commissionPercentOverride = package.CommissionPercentOverride,
                isDiscontinued = package.IsDiscontinued
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapPtPackage(package);
    }

    public async Task<PtPackageDto> DiscontinuePtPackageAsync(
        Guid id,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var package = await dbContext.PtPackages.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (package is null)
        {
            throw new DomainException("PT_PACKAGE_NOT_FOUND", "Không tìm thấy gói PT.", 404);
        }

        if (!package.IsDiscontinued)
        {
            var nowUtc = VietnamTime.NowUtc;
            package.IsDiscontinued = true;
            package.DiscontinuedAt = nowUtc;
            package.UpdatedAt = nowUtc;
            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: nameof(UserRole.Admin),
                action: "PT_PACKAGE_DISCONTINUED",
                entity: "PtPackage",
                entityId: package.Id.ToString(),
                metadata: new
                {
                    name = package.Name,
                    discontinuedAt = nowUtc
                },
                ipAddress: ipAddress,
                ct: ct);
        }

        return MapPtPackage(package);
    }

    public async Task<IReadOnlyList<PromotionDto>> ListPromotionsAsync(CancellationToken ct = default)
    {
        var rows = await dbContext.Promotions
            .AsNoTracking()
            .OrderByDescending(p => p.IsActive)
            .ThenByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

        var promoIds = rows.Select(p => p.Id).ToList();
        var issuedCounts = promoIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await dbContext.MemberVouchers
                .AsNoTracking()
                .Where(v => promoIds.Contains(v.PromotionId))
                .GroupBy(v => v.PromotionId)
                .Select(g => new { PromotionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.PromotionId, x => x.Count, ct);

        return rows
            .Select(p => MapPromotion(p, issuedCounts.TryGetValue(p.Id, out var count) ? count : 0))
            .ToList();
    }

    public Task<IReadOnlyList<PromotionDto>> ListActivePromotionsAsync(CancellationToken ct = default) =>
        ListActivePromotionsAsync(memberId: null, ct);

    public async Task<IReadOnlyList<PromotionDto>> ListActivePromotionsAsync(
        Guid? memberId,
        CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;
        var rows = await dbContext.Promotions
            .AsNoTracking()
            .Where(p =>
                p.IsActive &&
                p.ValidFrom <= nowUtc &&
                p.ValidTo >= nowUtc &&
                (!p.MaxUses.HasValue || p.UsedCount < p.MaxUses.Value))
            .OrderBy(p => p.ValidTo)
            .ThenByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

        if (!memberId.HasValue || rows.Count == 0)
        {
            return rows.Select(p => MapPromotion(p, 0)).ToList();
        }

        var promoIds = rows.Select(p => p.Id).ToList();
        var distributedPromoIds = (await dbContext.MemberVouchers
            .AsNoTracking()
            .Where(v => promoIds.Contains(v.PromotionId))
            .Select(v => v.PromotionId)
            .Distinct()
            .ToListAsync(ct))
            .ToHashSet();

        var availableMemberPromoIds = (await dbContext.MemberVouchers
            .AsNoTracking()
            .Where(v => v.MemberId == memberId.Value && promoIds.Contains(v.PromotionId) && !v.IsUsed)
            .Select(v => v.PromotionId)
            .ToListAsync(ct))
            .ToHashSet();

        return rows
            .Where(p => !distributedPromoIds.Contains(p.Id) || availableMemberPromoIds.Contains(p.Id))
            .Select(p => MapPromotion(p, 0))
            .ToList();
    }

    public async Task<IReadOnlyList<MemberVoucherDto>> ListMemberVouchersAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;
        var rows = await dbContext.MemberVouchers
            .AsNoTracking()
            .Include(v => v.Promotion)
            .Where(v => v.MemberId == memberId && !v.IsUsed && v.Promotion != null)
            .OrderByDescending(v => v.ReceivedAt)
            .ToListAsync(ct);

        var items = rows
            .Select(v =>
            {
                var p = v.Promotion!;
                var effectiveStatus = ResolveVoucherEffectiveStatus(v, p, nowUtc);
                return new MemberVoucherDto(
                    VoucherId: v.Id,
                    PromotionId: p.Id,
                    Code: p.Code,
                    Name: p.Name,
                    DiscountType: p.DiscountType.ToString(),
                    DiscountValue: p.DiscountValue,
                    ValidFrom: p.ValidFrom,
                    ValidTo: p.ValidTo,
                    IsPromotionActive: p.IsActive,
                    IsUsed: v.IsUsed,
                    ReceivedAt: v.ReceivedAt,
                    UsedAt: v.UsedAt,
                    InvoiceId: v.InvoiceId,
                    EffectiveStatus: effectiveStatus);
            })
            .OrderBy(v => VoucherStatusPriority(v.EffectiveStatus))
            .ThenBy(v => v.ValidTo)
            .ThenByDescending(v => v.ReceivedAt)
            .ToList();

        return items;
    }

    public async Task<int> DistributeActiveVouchersToMemberAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        if (memberId == Guid.Empty)
        {
            return 0;
        }

        var member = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct);
        if (member is null)
        {
            return 0;
        }

        var nowUtc = VietnamTime.NowUtc;
        var activePromos = await dbContext.Promotions
            .AsNoTracking()
            .Where(p => p.IsActive && p.ValidTo > nowUtc)
            .OrderBy(p => p.ValidTo)
            .ToListAsync(ct);

        if (activePromos.Count == 0)
        {
            return 0;
        }

        var existingPromoIds = (await dbContext.MemberVouchers
            .AsNoTracking()
            .Where(v => v.MemberId == memberId)
            .Select(v => v.PromotionId)
            .ToListAsync(ct))
            .ToHashSet();

        var newlyIssuedPromos = activePromos
            .Where(p => !existingPromoIds.Contains(p.Id))
            .ToList();

        if (newlyIssuedPromos.Count == 0)
        {
            return 0;
        }

        var newVouchers = newlyIssuedPromos
            .Select(p => new MemberVoucher
            {
                Id = Guid.NewGuid(),
                PromotionId = p.Id,
                MemberId = memberId,
                ReceivedAt = nowUtc,
                IsUsed = false
            })
            .ToList();

        dbContext.MemberVouchers.AddRange(newVouchers);
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            foreach (var v in newVouchers)
            {
                dbContext.Entry(v).State = EntityState.Detached;
            }
            return 0;
        }

        if (!member.IsLocked && notificationService is not null)
        {
            foreach (var promo in newlyIssuedPromos)
            {
                try
                {
                    await notificationService.CreateAndDispatchAsync(
                        memberId,
                        NotificationType.System,
                        BuildVoucherNotificationTitle(promo),
                        BuildVoucherNotificationBody(promo, nowUtc),
                        deepLink: "/member/plans",
                        dedupeKey: $"promo-voucher:{promo.Id}:{memberId}",
                        ct: ct);
                }
                catch
                {
                    // Không làm gián đoạn luồng đăng ký nếu push notification gặp lỗi tạm thời.
                }
            }
        }

        return newVouchers.Count;
    }

    public async Task<PromotionDto> CreatePromotionAsync(
        CreatePromotionRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var code = NormalizePromoCode(request.Code);
        var name = ValidateName(request.Name, "INVALID_PROMOTION_NAME", "Vui lòng nhập tên chương trình khuyến mãi.");
        var discountType = ParseDiscountType(request.DiscountType);
        ValidateDiscountValue(discountType, request.DiscountValue);
        ValidatePromoWindow(request.ValidFrom, request.ValidTo);

        if (request.MaxUses.HasValue && request.MaxUses.Value <= 0)
        {
            throw new DomainException(
                "INVALID_MAX_USES",
                "Số lượt sử dụng tối đa phải lớn hơn 0.",
                400);
        }

        if (await dbContext.Promotions.AnyAsync(p => p.Code == code, ct))
        {
            throw new DomainException(
                "PROMOTION_CODE_EXISTS",
                "Mã khuyến mãi đã tồn tại trong hệ thống.",
                409);
        }

        var nowUtc = VietnamTime.NowUtc;
        var promo = new Promotion
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = name,
            DiscountType = discountType,
            DiscountValue = Math.Round(request.DiscountValue, 2, MidpointRounding.AwayFromZero),
            MaxUses = request.MaxUses,
            UsedCount = 0,
            ValidFrom = request.ValidFrom.ToUniversalTime(),
            ValidTo = request.ValidTo.ToUniversalTime(),
            IsActive = request.IsActive,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.Promotions.Add(promo);
        await SavePromotionWithUniqueConflictHandlingAsync(code, existingId: null, ct);

        var distributedCount = 0;
        if (promo.IsActive && promo.ValidTo > nowUtc)
        {
            distributedCount = await DistributePromotionToAllMembersAsync(promo, nowUtc, ct);
        }

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "PROMOTION_CREATED",
            entity: "Promotion",
            entityId: promo.Id.ToString(),
            metadata: new
            {
                code = promo.Code,
                discountType = promo.DiscountType.ToString(),
                discountValue = promo.DiscountValue,
                maxUses = promo.MaxUses,
                validFrom = promo.ValidFrom,
                validTo = promo.ValidTo,
                isActive = promo.IsActive,
                issuedVoucherCount = distributedCount
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapPromotion(promo, distributedCount);
    }

    public async Task<PromotionDto> UpdatePromotionAsync(
        Guid id,
        UpdatePromotionRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var promo = await dbContext.Promotions.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (promo is null)
        {
            throw new DomainException("PROMOTION_NOT_FOUND", "Không tìm thấy mã khuyến mãi.", 404);
        }

        string? updatedCode = null;
        if (request.Code is not null)
        {
            updatedCode = NormalizePromoCode(request.Code);
            if (!string.Equals(updatedCode, promo.Code, StringComparison.Ordinal) &&
                await dbContext.Promotions.AnyAsync(p => p.Code == updatedCode && p.Id != promo.Id, ct))
            {
                throw new DomainException(
                    "PROMOTION_CODE_EXISTS",
                    "Mã khuyến mãi đã tồn tại trong hệ thống.",
                    409);
            }

            promo.Code = updatedCode;
        }

        if (request.Name is not null)
        {
            promo.Name = ValidateName(
                request.Name,
                "INVALID_PROMOTION_NAME",
                "Vui lòng nhập tên chương trình khuyến mãi.");
        }

        var nextDiscountType = request.DiscountType is not null
            ? ParseDiscountType(request.DiscountType)
            : promo.DiscountType;
        var nextDiscountValue = request.DiscountValue ?? promo.DiscountValue;
        ValidateDiscountValue(nextDiscountType, nextDiscountValue);
        promo.DiscountType = nextDiscountType;
        promo.DiscountValue = Math.Round(nextDiscountValue, 2, MidpointRounding.AwayFromZero);

        if (request.ClearMaxUses)
        {
            promo.MaxUses = null;
        }
        else if (request.MaxUses.HasValue)
        {
            if (request.MaxUses.Value <= 0)
            {
                throw new DomainException(
                    "INVALID_MAX_USES",
                    "Số lượt sử dụng tối đa phải lớn hơn 0.",
                    400);
            }

            if (request.MaxUses.Value < promo.UsedCount)
            {
                throw new DomainException(
                    "INVALID_MAX_USES",
                    "Số lượt sử dụng tối đa không được nhỏ hơn số lượt đã dùng.",
                    400);
            }

            promo.MaxUses = request.MaxUses.Value;
        }

        var nextValidFrom = request.ValidFrom?.ToUniversalTime() ?? promo.ValidFrom;
        var nextValidTo = request.ValidTo?.ToUniversalTime() ?? promo.ValidTo;
        ValidatePromoWindow(nextValidFrom, nextValidTo);
        promo.ValidFrom = nextValidFrom;
        promo.ValidTo = nextValidTo;

        if (request.IsActive.HasValue)
        {
            promo.IsActive = request.IsActive.Value;
        }

        var nowUtc = VietnamTime.NowUtc;
        promo.UpdatedAt = nowUtc;
        await SavePromotionWithUniqueConflictHandlingAsync(updatedCode ?? promo.Code, promo.Id, ct);

        if (promo.IsActive && promo.ValidTo > nowUtc)
        {
            await DistributePromotionToAllMembersAsync(promo, nowUtc, ct);
        }

        var issuedCount = await dbContext.MemberVouchers
            .AsNoTracking()
            .CountAsync(v => v.PromotionId == promo.Id, ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "PROMOTION_UPDATED",
            entity: "Promotion",
            entityId: promo.Id.ToString(),
            metadata: new
            {
                code = promo.Code,
                discountType = promo.DiscountType.ToString(),
                discountValue = promo.DiscountValue,
                maxUses = promo.MaxUses,
                validFrom = promo.ValidFrom,
                validTo = promo.ValidTo,
                isActive = promo.IsActive,
                issuedVoucherCount = issuedCount
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapPromotion(promo, issuedCount);
    }

    public async Task<PromotionPreviewDto> PreviewPromotionAsync(
        PreviewPromotionRequest request,
        CancellationToken ct = default)
    {
        var code = NormalizePromoCode(request.Code);

        var promo = await dbContext.Promotions
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Code == code, ct);

        if (promo is null)
        {
            throw new DomainException(
                "PROMOTION_NOT_FOUND",
                "Không tìm thấy mã khuyến mãi.",
                404);
        }

        var originalAmount = await ResolvePreviewAmountAsync(request, ct);
        var calc = PricingAndSubscriptionRules.CalculateDiscount(
            originalAmount,
            promo,
            VietnamTime.NowUtc);

        if (request.MemberId.HasValue)
        {
            await MemberVoucherHelper.ValidateMemberVoucherAsync(
                dbContext,
                promo.Id,
                request.MemberId.Value,
                ct);
        }

        return new PromotionPreviewDto(
            Code: promo.Code,
            Name: promo.Name,
            DiscountType: promo.DiscountType.ToString(),
            DiscountValue: promo.DiscountValue,
            OriginalAmountVnd: calc.OriginalAmountVnd,
            DiscountAmountVnd: calc.DiscountAmountVnd,
            FinalAmountVnd: calc.FinalAmountVnd);
    }

    private async Task<decimal> ResolvePreviewAmountAsync(
        PreviewPromotionRequest request,
        CancellationToken ct)
    {
        if (request.MembershipPlanId.HasValue && request.PtPackageId.HasValue)
        {
            throw new DomainException(
                "INVALID_PREVIEW_TARGET",
                "Chỉ chọn một gói hội viên hoặc một gói PT để áp thử mã khuyến mãi.",
                400);
        }

        if (request.MembershipPlanId.HasValue)
        {
            var plan = await dbContext.MembershipPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.MembershipPlanId.Value, ct);

            if (plan is null)
            {
                throw new DomainException("PLAN_NOT_FOUND", "Không tìm thấy gói hội viên.", 404);
            }

            if (plan.IsDiscontinued)
            {
                throw new DomainException(
                    "PLAN_DISCONTINUED",
                    "Gói hội viên này đã ngừng bán mới.",
                    400);
            }

            return plan.PriceVnd;
        }

        if (request.PtPackageId.HasValue)
        {
            var package = await dbContext.PtPackages
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.PtPackageId.Value, ct);

            if (package is null)
            {
                throw new DomainException("PT_PACKAGE_NOT_FOUND", "Không tìm thấy gói PT.", 404);
            }

            if (package.IsDiscontinued)
            {
                throw new DomainException(
                    "PT_PACKAGE_DISCONTINUED",
                    "Gói PT này đã ngừng bán mới.",
                    400);
            }

            return package.PriceVnd;
        }

        if (!request.AmountVnd.HasValue || request.AmountVnd.Value <= 0)
        {
            throw new DomainException(
                "INVALID_AMOUNT",
                "Vui lòng chọn gói tập hoặc nhập số tiền gốc lớn hơn 0 VNĐ.",
                400);
        }

        return RoundVnd(request.AmountVnd.Value);
    }

    private async Task SavePromotionWithUniqueConflictHandlingAsync(
        string code,
        Guid? existingId,
        CancellationToken ct)
    {
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            var conflict = existingId.HasValue
                ? await dbContext.Promotions.AnyAsync(p => p.Code == code && p.Id != existingId.Value, ct)
                : await dbContext.Promotions.AnyAsync(p => p.Code == code, ct);

            if (conflict)
            {
                throw new DomainException(
                    "PROMOTION_CODE_EXISTS",
                    "Mã khuyến mãi đã tồn tại trong hệ thống.",
                    409);
            }

            throw;
        }
    }

    private static string ValidateName(string? rawName, string errorCode, string emptyMessage)
    {
        var trimmed = rawName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new DomainException(errorCode, emptyMessage, 400);
        }

        if (trimmed.Length > 150)
        {
            throw new DomainException(errorCode, "Tên không được vượt quá 150 ký tự.", 400);
        }

        return trimmed;
    }

    private static string? NormalizeDescription(string? rawDescription)
    {
        if (string.IsNullOrWhiteSpace(rawDescription))
        {
            return null;
        }

        var trimmed = rawDescription.Trim();
        if (trimmed.Length > 1000)
        {
            throw new DomainException(
                "INVALID_DESCRIPTION",
                "Mô tả không được vượt quá 1000 ký tự.",
                400);
        }

        return trimmed;
    }

    private static void ValidatePositiveInt(int value, string code, string message)
    {
        if (value <= 0)
        {
            throw new DomainException(code, message, 400);
        }
    }

    private static void ValidateNonNegativeInt(int value, string code, string message)
    {
        if (value < 0)
        {
            throw new DomainException(code, message, 400);
        }
    }

    private static void ValidateNonNegativePrice(decimal priceVnd)
    {
        if (priceVnd < 0)
        {
            throw new DomainException(
                "INVALID_PRICE",
                "Giá gói tập không được nhỏ hơn 0 VNĐ.",
                400);
        }
    }

    private static void ValidateCommissionOverride(decimal value)
    {
        if (value < PtCommissionDefaults.MinCommissionPercent ||
            value > PtCommissionDefaults.MaxCommissionPercent)
        {
            throw new DomainException(
                "INVALID_COMMISSION_PERCENT",
                "Tỷ lệ hoa hồng ghi đè phải nằm trong khoảng từ 0% đến 30%.",
                400);
        }
    }

    private static string NormalizePromoCode(string? rawCode)
    {
        var trimmed = rawCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new DomainException(
                "INVALID_PROMOTION_CODE",
                "Vui lòng nhập mã khuyến mãi.",
                400);
        }

        if (trimmed.Length > 64)
        {
            throw new DomainException(
                "INVALID_PROMOTION_CODE",
                "Mã khuyến mãi không được vượt quá 64 ký tự.",
                400);
        }

        return trimmed;
    }

    private static DiscountType ParseDiscountType(string? rawType)
    {
        if (string.IsNullOrWhiteSpace(rawType) ||
            int.TryParse(rawType.Trim(), out _) ||
            !Enum.TryParse<DiscountType>(rawType.Trim(), ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(parsed))
        {
            throw new DomainException(
                "INVALID_DISCOUNT_TYPE",
                "Loại giảm giá không hợp lệ (chỉ chấp nhận Percent hoặc FixedAmount).",
                400);
        }

        return parsed;
    }

    private static void ValidateDiscountValue(DiscountType type, decimal value)
    {
        if (value <= 0)
        {
            throw new DomainException(
                "INVALID_DISCOUNT_VALUE",
                "Giá trị giảm giá phải lớn hơn 0.",
                400);
        }

        if (type == DiscountType.Percent && value > 100m)
        {
            throw new DomainException(
                "INVALID_DISCOUNT_VALUE",
                "Phần trăm giảm giá không được vượt quá 100%.",
                400);
        }
    }

    private static void ValidatePromoWindow(DateTimeOffset validFrom, DateTimeOffset validTo)
    {
        if (validTo.ToUniversalTime() <= validFrom.ToUniversalTime())
        {
            throw new DomainException(
                "INVALID_PROMOTION_WINDOW",
                "Thời điểm kết thúc phải lớn hơn thời điểm bắt đầu khuyến mãi.",
                400);
        }
    }

    private static decimal RoundVnd(decimal amount) =>
        Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    private static MembershipPlanDto MapPlan(MembershipPlan p) => new(
        Id: p.Id,
        Name: p.Name,
        Description: p.Description,
        DurationDays: p.DurationDays,
        DurationMonths: p.DurationMonths,
        PriceVnd: p.PriceVnd,
        IsDiscontinued: p.IsDiscontinued,
        DiscontinuedAt: p.DiscontinuedAt,
        CreatedAt: p.CreatedAt,
        UpdatedAt: p.UpdatedAt);

    private static PtPackageDto MapPtPackage(PtPackage p) => new(
        Id: p.Id,
        Name: p.Name,
        Description: p.Description,
        TotalSessions: p.TotalSessions,
        ValidityDays: p.ValidityDays,
        PriceVnd: p.PriceVnd,
        CommissionPercentOverride: p.CommissionPercentOverride,
        IsDiscontinued: p.IsDiscontinued,
        DiscontinuedAt: p.DiscontinuedAt,
        CreatedAt: p.CreatedAt,
        UpdatedAt: p.UpdatedAt);

    private async Task<int> DistributePromotionToAllMembersAsync(
        Promotion promo,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var members = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Member)
            .Select(u => new { u.Id, u.IsLocked })
            .ToListAsync(ct);

        if (members.Count == 0)
        {
            return 0;
        }

        var existingMemberIds = (await dbContext.MemberVouchers
            .AsNoTracking()
            .Where(v => v.PromotionId == promo.Id)
            .Select(v => v.MemberId)
            .ToListAsync(ct))
            .ToHashSet();

        var missingMembers = members
            .Where(m => !existingMemberIds.Contains(m.Id))
            .ToList();

        if (missingMembers.Count > 0)
        {
            var newVouchers = missingMembers
                .Select(m => new MemberVoucher
                {
                    Id = Guid.NewGuid(),
                    PromotionId = promo.Id,
                    MemberId = m.Id,
                    ReceivedAt = nowUtc,
                    IsUsed = false
                })
                .ToList();

            dbContext.MemberVouchers.AddRange(newVouchers);
            await dbContext.SaveChangesAsync(ct);
        }

        if (notificationService is not null)
        {
            var notifyTargets = missingMembers
                .Where(m => !m.IsLocked)
                .Select(m => m.Id)
                .ToList();

            if (notifyTargets.Count > 0)
            {
                try
                {
                    await notificationService.CreateAndDispatchBulkAsync(
                        notifyTargets,
                        NotificationType.System,
                        BuildVoucherNotificationTitle(promo),
                        BuildVoucherNotificationBody(promo, nowUtc),
                        deepLink: "/member/plans",
                        dedupeKeyBuilder: uid => $"promo-voucher:{promo.Id}:{uid}",
                        ct: ct);
                }
                catch
                {
                    // Không làm thất bại thao tác tạo mã nếu gửi thông báo gặp lỗi tạm thời.
                }
            }
        }

        return missingMembers.Count;
    }

    private static string BuildVoucherNotificationTitle(Promotion promo) =>
        $"Bạn nhận được vé giảm giá {promo.Code}";

    private static string BuildVoucherNotificationBody(Promotion promo, DateTimeOffset nowUtc)
    {
        var valueLabel = promo.DiscountType == DiscountType.Percent
            ? $"giảm {promo.DiscountValue:0.##}%"
            : $"giảm {VietnamTime.FormatVnd(promo.DiscountValue)}";

        var fromLabel = $"{VietnamTime.FormatDate(promo.ValidFrom)} {VietnamTime.FormatTime(promo.ValidFrom)}";
        var toLabel = $"{VietnamTime.FormatDate(promo.ValidTo)} {VietnamTime.FormatTime(promo.ValidTo)}";

        return promo.ValidFrom.ToUniversalTime() > nowUtc.ToUniversalTime()
            ? $"{promo.Name} ({valueLabel}). Hiệu lực từ {fromLabel} đến {toLabel}."
            : $"{promo.Name} ({valueLabel}). Áp dụng ngay đến {toLabel}.";
    }

    private static string ResolveVoucherEffectiveStatus(
        MemberVoucher voucher,
        Promotion promo,
        DateTimeOffset nowUtc)
    {
        if (voucher.IsUsed)
        {
            return "Used";
        }

        if (!promo.IsActive)
        {
            return "Inactive";
        }

        if (promo.MaxUses.HasValue && promo.UsedCount >= promo.MaxUses.Value)
        {
            return "Expired";
        }

        var utcNow = nowUtc.ToUniversalTime();
        if (utcNow > promo.ValidTo.ToUniversalTime())
        {
            return "Expired";
        }

        if (utcNow < promo.ValidFrom.ToUniversalTime())
        {
            return "Upcoming";
        }

        return "Available";
    }

    private static int VoucherStatusPriority(string effectiveStatus) => effectiveStatus switch
    {
        "Available" => 0,
        "Upcoming" => 1,
        "Used" => 2,
        "Expired" => 3,
        _ => 4
    };

    private static PromotionDto MapPromotion(Promotion p, int issuedVoucherCount = 0) => new(
        Id: p.Id,
        Code: p.Code,
        Name: p.Name,
        DiscountType: p.DiscountType.ToString(),
        DiscountValue: p.DiscountValue,
        MaxUses: p.MaxUses,
        UsedCount: p.UsedCount,
        ValidFrom: p.ValidFrom,
        ValidTo: p.ValidTo,
        IsActive: p.IsActive,
        CreatedAt: p.CreatedAt,
        UpdatedAt: p.UpdatedAt,
        IssuedVoucherCount: issuedVoucherCount);
}
