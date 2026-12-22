using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;

namespace SmartFitness.Core.Interfaces;

public interface IVnPayQueryClient
{
    Task<VnPayQueryDrResult> QueryTransactionAsync(
        Invoice invoice,
        CancellationToken ct = default);
}
