using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Rules;
using Xunit;

namespace SmartFitness.Tests;

public class PricingAndSubscriptionRulesTests
{
    private static Promotion BuildPromo(
        DiscountType type,
        decimal value,
        DateTimeOffset nowUtc,
        int? maxUses = null,
        int usedCount = 0,
        bool isActive = true,
        int startOffsetDays = -1,
        int endOffsetDays = 7) => new()
    {
        Id = Guid.NewGuid(),
        Code = "TESTPROMO",
        Name = "Khuyến mãi kiểm thử",
        DiscountType = type,
        DiscountValue = value,
        MaxUses = maxUses,
        UsedCount = usedCount,
        ValidFrom = nowUtc.AddDays(startOffsetDays),
        ValidTo = nowUtc.AddDays(endOffsetDays),
        IsActive = isActive,
        CreatedAt = nowUtc,
        UpdatedAt = nowUtc
    };

    [Fact]
    public void CalculateDiscount_PercentDiscount_ComputesAccurateTotals()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
        var promo = BuildPromo(DiscountType.Percent, 15m, nowUtc);

        var calc = PricingAndSubscriptionRules.CalculateDiscount(1_000_000m, promo, nowUtc);

        Assert.Equal(1_000_000m, calc.OriginalAmountVnd);
        Assert.Equal(150_000m, calc.DiscountAmountVnd);
        Assert.Equal(850_000m, calc.FinalAmountVnd);
    }

    [Fact]
    public void CalculateDiscount_PercentOver100_IsClampedToOriginalAmount()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
        var promo = BuildPromo(DiscountType.Percent, 125m, nowUtc);

        var calc = PricingAndSubscriptionRules.CalculateDiscount(500_000m, promo, nowUtc);

        Assert.Equal(500_000m, calc.DiscountAmountVnd);
        Assert.Equal(0m, calc.FinalAmountVnd);
    }

    [Fact]
    public void CalculateDiscount_FixedAmountExceedingOriginal_IsClampedToOriginalAmount()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
        var promo = BuildPromo(DiscountType.FixedAmount, 800_000m, nowUtc);

        var calc = PricingAndSubscriptionRules.CalculateDiscount(500_000m, promo, nowUtc);

        Assert.Equal(500_000m, calc.DiscountAmountVnd);
        Assert.Equal(0m, calc.FinalAmountVnd);
    }

    [Fact]
    public void CalculateDiscount_ExpiredInactiveOrMaxedOut_ThrowsDomainException()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

        var expired = BuildPromo(DiscountType.Percent, 10m, nowUtc, startOffsetDays: -10, endOffsetDays: -1);
        var expiredEx = Assert.Throws<DomainException>(() =>
            PricingAndSubscriptionRules.CalculateDiscount(1_000_000m, expired, nowUtc));
        Assert.Equal("PROMOTION_EXPIRED", expiredEx.Code);
        Assert.Equal(400, expiredEx.StatusCode);

        var notStarted = BuildPromo(DiscountType.Percent, 10m, nowUtc, startOffsetDays: 2, endOffsetDays: 10);
        var notStartedEx = Assert.Throws<DomainException>(() =>
            PricingAndSubscriptionRules.CalculateDiscount(1_000_000m, notStarted, nowUtc));
        Assert.Equal("PROMOTION_NOT_YET_VALID", notStartedEx.Code);

        var inactive = BuildPromo(DiscountType.Percent, 10m, nowUtc, isActive: false);
        var inactiveEx = Assert.Throws<DomainException>(() =>
            PricingAndSubscriptionRules.CalculateDiscount(1_000_000m, inactive, nowUtc));
        Assert.Equal("PROMOTION_INACTIVE", inactiveEx.Code);

        var maxed = BuildPromo(DiscountType.FixedAmount, 50_000m, nowUtc, maxUses: 5, usedCount: 5);
        var maxedEx = Assert.Throws<DomainException>(() =>
            PricingAndSubscriptionRules.CalculateDiscount(1_000_000m, maxed, nowUtc));
        Assert.Equal("PROMOTION_MAX_USES_REACHED", maxedEx.Code);
    }

    [Fact]
    public void CalculateHvRenewalWindow_ActiveExistingEnd_StacksDurationOnTop()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
        var existingEnd = nowUtc.AddDays(10);

        var window = PricingAndSubscriptionRules.CalculateHvRenewalWindow(existingEnd, 30, nowUtc);

        Assert.Equal(nowUtc, window.StartAt);
        Assert.Equal(nowUtc.AddDays(40), window.EndAt);
    }

    [Fact]
    public void CalculateHvRenewalWindow_NullOrExpiredExistingEnd_StartsFreshFromNow()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

        var fresh = PricingAndSubscriptionRules.CalculateHvRenewalWindow(null, 30, nowUtc);
        Assert.Equal(nowUtc, fresh.StartAt);
        Assert.Equal(nowUtc.AddDays(30), fresh.EndAt);

        var expired = PricingAndSubscriptionRules.CalculateHvRenewalWindow(nowUtc.AddDays(-5), 30, nowUtc);
        Assert.Equal(nowUtc, expired.StartAt);
        Assert.Equal(nowUtc.AddDays(30), expired.EndAt);
    }

    [Fact]
    public void CanPurchasePtPackage_DifferentPtWithRemainingSessions_ReturnsFalseAndThrows409()
    {
        var currentPtId = Guid.NewGuid();
        var otherPtId = Guid.NewGuid();

        Assert.False(PricingAndSubscriptionRules.CanPurchasePtPackage(currentPtId, 3, otherPtId));

        var ex = Assert.Throws<DomainException>(() =>
            PricingAndSubscriptionRules.EnsureCanPurchasePtPackage(currentPtId, 3, otherPtId));
        Assert.Equal("PT_PACKAGE_CONFLICT", ex.Code);
        Assert.Equal(409, ex.StatusCode);
    }

    [Fact]
    public void CanPurchasePtPackage_SamePtOrZeroRemainingOrNone_AllowsPurchase()
    {
        var currentPtId = Guid.NewGuid();
        var otherPtId = Guid.NewGuid();

        Assert.True(PricingAndSubscriptionRules.CanPurchasePtPackage(currentPtId, 5, currentPtId));
        Assert.True(PricingAndSubscriptionRules.CanPurchasePtPackage(currentPtId, 0, otherPtId));
        Assert.True(PricingAndSubscriptionRules.CanPurchasePtPackage(null, 0, otherPtId));
    }

    [Fact]
    public void ResolveCommissionRate_UsesOverrideOrPtDefaultAndEnforcesMax30Percent()
    {
        var ptProfile = new PtProfile { CommissionPercent = 8m };
        var packageWithoutOverride = new PtPackage { CommissionPercentOverride = null };
        var packageWithOverride = new PtPackage { CommissionPercentOverride = 12.5m };
        var packageOverCap = new PtPackage { CommissionPercentOverride = 31m };

        Assert.Equal(8m, PricingAndSubscriptionRules.ResolveCommissionRate(ptProfile, packageWithoutOverride));
        Assert.Equal(12.5m, PricingAndSubscriptionRules.ResolveCommissionRate(ptProfile, packageWithOverride));

        var ex = Assert.Throws<DomainException>(() =>
            PricingAndSubscriptionRules.ResolveCommissionRate(ptProfile, packageOverCap));
        Assert.Equal("INVALID_COMMISSION_PERCENT", ex.Code);
        Assert.Equal(400, ex.StatusCode);
    }
}
