using SmartFitness.Core.Rules;

namespace SmartFitness.Infra.Services;

public sealed class VnPayOptions
{
    public const string SectionName = "VnPay";
    public const string ModeSandbox = "Sandbox";
    public const string ModeMock = "Mock";
    public const string DefaultSandboxBaseUrl = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
    public const string DefaultSandboxQueryUrl = "https://sandbox.vnpayment.vn/merchant_webapi/api/transaction";
    public const string DefaultReturnUrl = "http://localhost:5173/payment/vnpay-return";
    public const string DefaultIpnUrl = "http://localhost:5006/api/v1/payments/vnpay/ipn";

    public string Mode { get; set; } = ModeSandbox;
    public string TmnCode { get; set; } = string.Empty;
    public string HashSecret { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = DefaultSandboxBaseUrl;
    public string? MockBaseUrl { get; set; }
    public string QueryUrl { get; set; } = DefaultSandboxQueryUrl;
    public string ReturnUrl { get; set; } = DefaultReturnUrl;
    public string IpnUrl { get; set; } = DefaultIpnUrl;

    public bool IsConfigured() =>
        !IsPlaceholderOrEmpty(TmnCode) &&
        !IsPlaceholderOrEmpty(HashSecret) &&
        !string.IsNullOrWhiteSpace(BaseUrl) &&
        !string.IsNullOrWhiteSpace(ReturnUrl);

    public string ResolveMockGatewayUrl(string? requestOrigin = null)
    {
        if (!string.IsNullOrWhiteSpace(MockBaseUrl))
        {
            return MockBaseUrl.Trim();
        }

        if (!string.IsNullOrWhiteSpace(requestOrigin) &&
            Uri.TryCreate(requestOrigin.Trim(), UriKind.Absolute, out var originUri) &&
            (string.Equals(originUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(originUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            return $"{originUri.Scheme}://{originUri.Authority}/mock-payment/vnpay";
        }

        if (Uri.TryCreate(ReturnUrl, UriKind.Absolute, out var returnUri))
        {
            return $"{returnUri.Scheme}://{returnUri.Authority}/mock-payment/vnpay";
        }

        return "http://localhost:5173/mock-payment/vnpay";
    }

    public VnPayConfig ToConfig(string? overrideBaseUrl = null) => new(
        TmnCode: TmnCode,
        HashSecret: HashSecret,
        BaseUrl: string.IsNullOrWhiteSpace(overrideBaseUrl) ? BaseUrl : overrideBaseUrl,
        ReturnUrl: ReturnUrl,
        QueryUrl: QueryUrl,
        IpnUrl: IpnUrl);

    public static bool IsPlaceholderOrEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ||
        string.Equals(value.Trim(), "CHANGE_ME", StringComparison.OrdinalIgnoreCase);
}
