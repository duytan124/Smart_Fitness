using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.BackgroundJobs;

public sealed class VnPayBackgroundJobs(
    SmartFitnessDbContext dbContext,
    IVnPayQueryClient vnPayQueryClient,
    IOrderPaymentService orderPaymentService,
    IEventLogService eventLogService,
    ILogger<VnPayBackgroundJobs> logger)
{
    public const int MaxQueryDrAttempts = 3;
    public const int BatchSize = 50;
    public static readonly TimeSpan QueryDrMinAge = TimeSpan.FromMinutes(3);

    public async Task<int> ExpirePendingInvoicesAsync(CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;
        var overdue = await dbContext.Invoices
            .Where(i => i.Status == InvoiceStatus.Pending && i.ExpiresAt <= nowUtc)
            .Take(BatchSize * 2)
            .ToListAsync(ct);

        if (overdue.Count == 0)
        {
            return 0;
        }

        foreach (var invoice in overdue)
        {
            invoice.Status = InvoiceStatus.Expired;
            invoice.UpdatedAt = nowUtc;
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: null,
            actorRole: "System",
            action: "INVOICES_EXPIRED_BATCH",
            entity: "invoices",
            entityId: null,
            metadata: new
            {
                expiredCount = overdue.Count,
                txnRefs = overdue.Select(i => i.VnpTxnRef).ToArray()
            },
            ipAddress: null,
            ct: ct);

        return overdue.Count;
    }

    public async Task<int> QueryPendingVnPayOrdersAsync(CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;
        var cutoff = nowUtc - QueryDrMinAge;

        var pendingOrders = await dbContext.Invoices
            .Where(i =>
                i.PaymentMethod == PaymentMethod.VnPay &&
                i.Status == InvoiceStatus.Pending &&
                i.CreatedAt <= cutoff &&
                i.QueryDrAttempts < MaxQueryDrAttempts)
            .OrderBy(i => i.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        var confirmedCount = 0;

        foreach (var invoice in pendingOrders)
        {
            invoice.QueryDrAttempts += 1;
            invoice.LastQueryDrAt = nowUtc;
            invoice.UpdatedAt = nowUtc;
            await dbContext.SaveChangesAsync(ct);

            var result = await vnPayQueryClient.QueryTransactionAsync(invoice, ct);
            if (!result.RequestSucceeded)
            {
                logger.LogWarning(
                    "QueryDR lần {Attempt}/{Max} thất bại cho đơn {VnpTxnRef}: {Message}",
                    invoice.QueryDrAttempts,
                    MaxQueryDrAttempts,
                    invoice.VnpTxnRef,
                    result.Message);
                continue;
            }

            if (result.IsPaid)
            {
                var confirm = await orderPaymentService.ConfirmPaidInvoiceFromQueryDrAsync(
                    invoice.VnpTxnRef,
                    result.TransactionNo,
                    result.ResponseCode,
                    result.AmountVnd,
                    ct);

                if (string.Equals(confirm.RspCode, "00", StringComparison.Ordinal))
                {
                    confirmedCount++;
                }
            }
        }

        return confirmedCount;
    }
}
