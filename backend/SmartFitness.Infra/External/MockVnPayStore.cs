using Microsoft.Extensions.Caching.Memory;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Infra.External;

public interface IMockVnPayStore
{
    void RecordResult(string vnpTxnRef, VnPayQueryDrResult result);

    bool TryGetResult(string vnpTxnRef, out VnPayQueryDrResult result);
}

public sealed class InMemoryMockVnPayStore(IMemoryCache cache) : IMockVnPayStore
{
    private const string Prefix = "mock-vnpay-result:";

    public void RecordResult(string vnpTxnRef, VnPayQueryDrResult result)
    {
        if (string.IsNullOrWhiteSpace(vnpTxnRef))
        {
            return;
        }

        cache.Set(Prefix + vnpTxnRef.Trim(), result, TimeSpan.FromHours(2));
    }

    public bool TryGetResult(string vnpTxnRef, out VnPayQueryDrResult result)
    {
        if (!string.IsNullOrWhiteSpace(vnpTxnRef) &&
            cache.TryGetValue(Prefix + vnpTxnRef.Trim(), out VnPayQueryDrResult? cached) &&
            cached is not null)
        {
            result = cached;
            return true;
        }

        result = default!;
        return false;
    }
}

public sealed class CompositeVnPayQueryClient(
    HttpVnPayQueryClient httpClient,
    IMockVnPayStore mockStore) : IVnPayQueryClient
{
    public Task<VnPayQueryDrResult> QueryTransactionAsync(
        Invoice invoice,
        CancellationToken ct = default)
    {
        if (mockStore.TryGetResult(invoice.VnpTxnRef, out var mockResult))
        {
            return Task.FromResult(mockResult);
        }

        return httpClient.QueryTransactionAsync(invoice, ct);
    }
}
