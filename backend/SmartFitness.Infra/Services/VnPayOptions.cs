using SmartFitness.Core.Rules;

namespace SmartFitness.Infra.Services;

public sealed class VnPayOptions
{
    public const string SectionName = "VnPay";
    public const string DefaultSandboxBaseUrl = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
    public const string DefaultSandboxQueryUrl = "https://sandbox.vnpayment.vn/merchant_webapi/api/transaction";
    public const string DefaultReturnUrl = "http://localhost:5173/payment/vnpay-return";
    public const string DefaultIpnUrl = "http://localhost:5006/api/v1/payments/vnpay/ipn";

    public string TmnCode { get; set; } = string.Empty;
    public string HashSecret { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = DefaultSandboxBaseUrl;
    public string QueryUrl { get; set; } = DefaultSandboxQueryUrl;
    public string ReturnUrl { get; set; } = DefaultReturnUrl;
    public string IpnUrl { get; set; } = DefaultIpnUrl;

    public bool IsConfigured() =>
        !IsPlaceholderOrEmpty(TmnCode) &&
        !IsPlaceholderOrEmpty(HashSecret) &&
        !string.IsNullOrWhiteSpace(BaseUrl) &&
        !string.IsNullOrWhiteSpace(ReturnUrl);

    public VnPayConfig ToConfig() => new(
        TmnCode: TmnCode,
        HashSecret: HashSecret,
        BaseUrl: BaseUrl,
        ReturnUrl: ReturnUrl,
        QueryUrl: QueryUrl,
        IpnUrl: IpnUrl);

    public static bool IsPlaceholderOrEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ||
        string.Equals(value.Trim(), "CHANGE_ME", StringComparison.OrdinalIgnoreCase);
}
