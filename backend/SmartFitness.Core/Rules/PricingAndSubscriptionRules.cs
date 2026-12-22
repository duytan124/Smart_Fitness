using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

public sealed record PricingCalculation(
    decimal OriginalAmountVnd,
    decimal DiscountAmountVnd,
    decimal FinalAmountVnd);

public sealed record SubscriptionWindow(
    DateTimeOffset StartAt,
    DateTimeOffset EndAt);

/// <summary>
/// Quy tắc nghiệp vụ tính giảm giá, cộng dồn gia hạn HV, xung đột PT (BR-09) và hoa hồng PT.
/// </summary>
public static class PricingAndSubscriptionRules
{
    public static PricingCalculation CalculateDiscount(
        decimal originalAmountVnd,
        Promotion promo,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(promo);

        if (originalAmountVnd < 0)
        {
            throw new DomainException(
                "INVALID_AMOUNT",
                "Số tiền gốc không được nhỏ hơn 0 VNĐ.",
                400);
        }

        if (!promo.IsActive)
        {
            throw new DomainException(
                "PROMOTION_INACTIVE",
                "Mã khuyến mãi đã ngừng hoạt động.",
                400);
        }

        var utcNow = nowUtc.ToUniversalTime();
        if (utcNow < promo.ValidFrom.ToUniversalTime())
        {
            throw new DomainException(
                "PROMOTION_NOT_YET_VALID",
                "Mã khuyến mãi chưa đến thời gian áp dụng.",
                400);
        }

        if (utcNow > promo.ValidTo.ToUniversalTime())
        {
            throw new DomainException(
                "PROMOTION_EXPIRED",
                "Mã khuyến mãi đã hết hạn sử dụng.",
                400);
        }

        if (promo.MaxUses.HasValue && promo.UsedCount >= promo.MaxUses.Value)
        {
            throw new DomainException(
                "PROMOTION_MAX_USES_REACHED",
                "Mã khuyến mãi đã đạt giới hạn số lượt sử dụng.",
                400);
        }

        var rawDiscount = promo.DiscountType switch
        {
            DiscountType.Percent => Math.Round(
                originalAmountVnd * promo.DiscountValue / 100m,
                0,
                MidpointRounding.AwayFromZero),
            DiscountType.FixedAmount => Math.Round(
                promo.DiscountValue,
                0,
                MidpointRounding.AwayFromZero),
            _ => throw new DomainException(
                "INVALID_DISCOUNT_TYPE",
                "Loại giảm giá của mã khuyến mãi không hợp lệ.",
                400)
        };

        var discountAmount = Math.Clamp(rawDiscount, 0m, originalAmountVnd);
        var finalAmount = originalAmountVnd - discountAmount;

        return new PricingCalculation(originalAmountVnd, discountAmount, finalAmount);
    }

    public static SubscriptionWindow CalculateHvRenewalWindow(
        DateTimeOffset? existingActiveEndAt,
        int durationDays,
        DateTimeOffset nowUtc)
    {
        if (durationDays <= 0)
        {
            throw new DomainException(
                "INVALID_DURATION",
                "Thời hạn gói hội viên phải lớn hơn 0 ngày.",
                400);
        }

        var utcNow = nowUtc.ToUniversalTime();
        if (existingActiveEndAt.HasValue && existingActiveEndAt.Value.ToUniversalTime() > utcNow)
        {
            var stackedEnd = existingActiveEndAt.Value.ToUniversalTime().AddDays(durationDays);
            return new SubscriptionWindow(utcNow, stackedEnd);
        }

        return new SubscriptionWindow(utcNow, utcNow.AddDays(durationDays));
    }

    public static bool CanPurchasePtPackage(
        Guid? existingActivePtId,
        int existingRemainingSessions,
        Guid targetPtId)
    {
        if (existingActivePtId.HasValue &&
            existingRemainingSessions > 0 &&
            existingActivePtId.Value != targetPtId)
        {
            return false;
        }

        return true;
    }

    public static void EnsureCanPurchasePtPackage(
        Guid? existingActivePtId,
        int existingRemainingSessions,
        Guid targetPtId)
    {
        if (!CanPurchasePtPackage(existingActivePtId, existingRemainingSessions, targetPtId))
        {
            throw new DomainException(
                "PT_PACKAGE_CONFLICT",
                "Hội viên vẫn còn buổi tập trong gói PT hiện tại với một huấn luyện viên khác. Vui lòng hoàn tất gói hiện tại trước khi mua gói với huấn luyện viên mới.",
                409);
        }
    }

    public static decimal ResolveCommissionRate(PtProfile ptProfile, PtPackage ptPackage)
    {
        ArgumentNullException.ThrowIfNull(ptProfile);
        ArgumentNullException.ThrowIfNull(ptPackage);

        var rate = ptPackage.CommissionPercentOverride ?? ptProfile.CommissionPercent;
        if (rate < PtCommissionDefaults.MinCommissionPercent ||
            rate > PtCommissionDefaults.MaxCommissionPercent)
        {
            throw new DomainException(
                "INVALID_COMMISSION_PERCENT",
                "Tỷ lệ hoa hồng phải nằm trong khoảng từ 0% đến 30%.",
                400);
        }

        return Math.Round(rate, 2, MidpointRounding.AwayFromZero);
    }
}
