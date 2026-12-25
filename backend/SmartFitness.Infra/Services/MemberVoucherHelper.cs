using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

internal static class MemberVoucherHelper
{
    public static async Task ValidateMemberVoucherAsync(
        SmartFitnessDbContext dbContext,
        Guid promotionId,
        Guid memberId,
        CancellationToken ct)
    {
        var voucher = await dbContext.MemberVouchers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                v => v.PromotionId == promotionId && v.MemberId == memberId,
                ct);

        if (voucher is not null)
        {
            if (voucher.IsUsed)
            {
                throw new DomainException(
                    "VOUCHER_ALREADY_USED",
                    "Tài khoản hội viên đã sử dụng vé giảm giá này rồi.",
                    409);
            }

            return;
        }

        var hasDistributedVouchers = await dbContext.MemberVouchers
            .AsNoTracking()
            .AnyAsync(v => v.PromotionId == promotionId, ct);

        if (hasDistributedVouchers)
        {
            throw new DomainException(
                "VOUCHER_NOT_ASSIGNED",
                "Tài khoản hội viên chưa được cấp vé giảm giá này.",
                403);
        }
    }

    public static async Task MarkRedeemedIfPresentAsync(
        SmartFitnessDbContext dbContext,
        Guid promotionId,
        Guid memberId,
        Guid invoiceId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var voucher = await dbContext.MemberVouchers
            .FirstOrDefaultAsync(
                v => v.PromotionId == promotionId && v.MemberId == memberId,
                ct);

        if (voucher is null || voucher.IsUsed)
        {
            return;
        }

        voucher.IsUsed = true;
        voucher.UsedAt = nowUtc;
        voucher.InvoiceId = invoiceId;
    }
}
