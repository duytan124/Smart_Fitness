using SmartFitness.Core.DTOs.Billing;

namespace SmartFitness.Core.Interfaces;

public interface IOrderPaymentService
{
    Task<CreateOrderResponse> CreateVnPayOrderAsync(
        Guid memberId,
        CreateOrderRequest request,
        string clientIp,
        CancellationToken ct = default);

    Task<CreateOrderResponse> CreateVnPayOrderAsync(
        Guid memberId,
        CreateOrderRequest request,
        string clientIp,
        bool allowMockGateway,
        string? requestOrigin = null,
        CancellationToken ct = default);

    Task<VnPayReturnResultDto> ProcessVnPayReturnAsync(
        IDictionary<string, string> queryParams,
        CancellationToken ct = default);

    Task<VnPayReturnResultDto> ProcessVnPayReturnAsync(
        IDictionary<string, string> queryParams,
        bool allowSandboxFallback,
        CancellationToken ct = default);

    Task<VnPayReturnResultDto> SyncVnPayOrderFromReturnAsync(
        IDictionary<string, string> queryParams,
        bool allowSandboxFallback,
        string? clientIp = null,
        CancellationToken ct = default);

    Task<VnPayReturnResultDto> ConfirmSandboxOrderFromSignedReturnAsync(
        IDictionary<string, string> queryParams,
        bool isDevelopment,
        string? clientIp = null,
        CancellationToken ct = default);

    Task<VnPayIpnResponse> ProcessVnPayIpnAsync(
        IDictionary<string, string> queryParams,
        string? clientIp = null,
        CancellationToken ct = default);

    Task<VnPayIpnResponse> ConfirmPaidInvoiceFromQueryDrAsync(
        string vnpTxnRef,
        string? vnpTransactionNo,
        string? vnpResponseCode,
        decimal? verifiedAmountVnd,
        CancellationToken ct = default);

    Task<InvoiceDto> GetOrderAsync(
        Guid orderId,
        Guid requesterId,
        bool isAdminOrStaff,
        CancellationToken ct = default);

    Task<IReadOnlyList<InvoiceDto>> ListMemberInvoicesAsync(
        Guid memberId,
        CancellationToken ct = default);
}
