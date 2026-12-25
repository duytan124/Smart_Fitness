using SmartFitness.Core.DTOs.Billing;

namespace SmartFitness.Core.Interfaces;

public interface IMockPaymentGatewayService
{
    Task<MockPaymentSessionDto> GetSessionAsync(
        IDictionary<string, string> queryParams,
        CancellationToken ct = default);

    Task<CompleteMockPaymentResponse> CompletePaymentAsync(
        CompleteMockPaymentRequest request,
        string? clientIp = null,
        CancellationToken ct = default);
}
