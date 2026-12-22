using SmartFitness.Core.DTOs.Billing;

namespace SmartFitness.Core.Interfaces;

public interface ICashPaymentService
{
    Task<CashPaymentResponse> RecordCashPaymentAsync(
        Guid staffId,
        CashPaymentRequest request,
        CancellationToken ct = default,
        string? ipAddress = null);

    Task<DailyReconciliationDto> GetDailyReconciliationAsync(
        DateOnly date,
        Guid? staffId = null,
        CancellationToken ct = default);
}
