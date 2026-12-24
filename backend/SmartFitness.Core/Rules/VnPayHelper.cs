using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;

namespace SmartFitness.Core.Rules;

public sealed record VnPayConfig(
    string TmnCode,
    string HashSecret,
    string BaseUrl,
    string ReturnUrl,
    string QueryUrl = "",
    string IpnUrl = "");

/// <summary>
/// Tiện ích thuần (stateless) ký và kiểm tra chữ ký HMAC-SHA512 theo chuẩn VNPay v2.1.0.
/// </summary>
public static class VnPayHelper
{
    public const string Version = "2.1.0";
    public const string PayCommand = "pay";
    public const string QueryDrCommand = "querydr";
    public const string CurrencyVnd = "VND";
    public const string OrderTypeOther = "other";
    public const string LocaleVn = "vn";
    public const int DefaultExpiryMinutes = 15;

    public static string FormatVnPayTimestamp(DateTimeOffset time)
    {
        return VietnamTime.ToVietnamTime(time).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
    }

    public static long ToVnPayAmount(decimal amountVnd)
    {
        return (long)Math.Round(amountVnd * 100m, 0, MidpointRounding.AwayFromZero);
    }

    public static string BuildSignedDataString(IDictionary<string, string> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        var sorted = parameters
            .Where(kvp =>
                !string.IsNullOrEmpty(kvp.Key) &&
                !string.IsNullOrEmpty(kvp.Value) &&
                !string.Equals(kvp.Key, "vnp_SecureHash", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(kvp.Key, "vnp_SecureHashType", StringComparison.OrdinalIgnoreCase))
            .OrderBy(kvp => kvp.Key, StringComparer.Ordinal);

        var builder = new StringBuilder();
        foreach (var kvp in sorted)
        {
            if (builder.Length > 0)
            {
                builder.Append('&');
            }

            builder.Append(WebUtility.UrlEncode(kvp.Key));
            builder.Append('=');
            builder.Append(WebUtility.UrlEncode(kvp.Value));
        }

        return builder.ToString();
    }

    public static string ComputeHmacSha512(string data, string hashSecret)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(hashSecret);

        var keyBytes = Encoding.UTF8.GetBytes(hashSecret);
        var dataBytes = Encoding.UTF8.GetBytes(data);
        using var hmac = new HMACSHA512(keyBytes);
        var hashBytes = hmac.ComputeHash(dataBytes);
        return Convert.ToHexStringLower(hashBytes);
    }

    public static bool VerifySignature(IDictionary<string, string> queryParams, string hashSecret)
    {
        if (queryParams is null || string.IsNullOrWhiteSpace(hashSecret))
        {
            return false;
        }

        string? receivedHash = null;
        foreach (var kvp in queryParams)
        {
            if (string.Equals(kvp.Key, "vnp_SecureHash", StringComparison.OrdinalIgnoreCase))
            {
                receivedHash = kvp.Value;
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(receivedHash))
        {
            return false;
        }

        var signData = BuildSignedDataString(queryParams);
        var computedHash = ComputeHmacSha512(signData, hashSecret);

        var expectedBytes = Encoding.UTF8.GetBytes(computedHash);
        var actualBytes = Encoding.UTF8.GetBytes(receivedHash.Trim().ToLowerInvariant());

        return CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    public static string BuildPaymentUrl(
        VnPayConfig config,
        Invoice invoice,
        string clientIp,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(invoice);

        if (string.IsNullOrWhiteSpace(config.TmnCode) ||
            string.IsNullOrWhiteSpace(config.HashSecret) ||
            string.IsNullOrWhiteSpace(config.BaseUrl) ||
            string.IsNullOrWhiteSpace(config.ReturnUrl))
        {
            throw new DomainException(
                "VNPAY_NOT_CONFIGURED",
                "Cổng thanh toán VNPay chưa được cấu hình đầy đủ.",
                503);
        }

        var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? "127.0.0.1" : clientIp.Trim();
        if (normalizedIp is "0.0.0.1" or "::1")
        {
            normalizedIp = "127.0.0.1";
        }
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Version"] = Version,
            ["vnp_Command"] = PayCommand,
            ["vnp_TmnCode"] = config.TmnCode,
            ["vnp_Amount"] = ToVnPayAmount(invoice.FinalAmountVnd).ToString(CultureInfo.InvariantCulture),
            ["vnp_CurrCode"] = CurrencyVnd,
            ["vnp_TxnRef"] = invoice.VnpTxnRef,
            ["vnp_OrderInfo"] = $"Thanh toan don hang {invoice.VnpTxnRef}",
            ["vnp_OrderType"] = OrderTypeOther,
            ["vnp_Locale"] = LocaleVn,
            ["vnp_ReturnUrl"] = config.ReturnUrl,
            ["vnp_IpAddr"] = normalizedIp,
            ["vnp_CreateDate"] = FormatVnPayTimestamp(nowUtc),
            ["vnp_ExpireDate"] = FormatVnPayTimestamp(nowUtc.AddMinutes(DefaultExpiryMinutes))
        };

        var queryData = BuildSignedDataString(parameters);
        var secureHash = ComputeHmacSha512(queryData, config.HashSecret);
        var separator = config.BaseUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";

        return $"{config.BaseUrl}{separator}{queryData}&vnp_SecureHash={secureHash}";
    }

    public static string BuildQueryDrChecksum(
        string requestId,
        string tmnCode,
        string txnRef,
        string transactionDate,
        string createDate,
        string ipAddr,
        string orderInfo,
        string hashSecret)
    {
        var raw = string.Join(
            '|',
            requestId,
            Version,
            QueryDrCommand,
            tmnCode,
            txnRef,
            transactionDate,
            createDate,
            ipAddr,
            orderInfo);

        return ComputeHmacSha512(raw, hashSecret);
    }
}
