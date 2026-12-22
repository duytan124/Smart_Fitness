using System.Net;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Rules;
using Xunit;

namespace SmartFitness.Tests;

public class VnPayHelperTests
{
    private const string TestTmnCode = "SANDBOX01";
    private const string TestSecret = "TEST_VNPAY_HASH_SECRET_UNIT_TESTS_ONLY";
    private const string TestBaseUrl = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
    private const string TestReturnUrl = "http://localhost:5173/payment/vnpay-return";

    [Fact]
    public void FormatVnPayTimestamp_ConvertsUtcToVietnamTime()
    {
        // 2026-12-22 18:30:45 UTC -> 2026-12-23 01:30:45 +07:00
        var utc = new DateTimeOffset(2026, 12, 22, 18, 30, 45, TimeSpan.Zero);

        var formatted = VnPayHelper.FormatVnPayTimestamp(utc);

        Assert.Equal("20261223013045", formatted);
    }

    [Fact]
    public void BuildSignedDataString_IsDeterministicSortsOrdinalAndSkipsEmptyAndHashFields()
    {
        var paramsA = new Dictionary<string, string>
        {
            ["vnp_TxnRef"] = "SF001",
            ["vnp_Amount"] = "50000000",
            ["vnp_OrderInfo"] = "Thanh toan goi tap",
            ["vnp_Empty"] = "",
            ["vnp_SecureHash"] = "ignored_hash",
            ["vnp_SecureHashType"] = "SHA512"
        };

        var paramsB = new Dictionary<string, string>
        {
            ["vnp_OrderInfo"] = "Thanh toan goi tap",
            ["vnp_TxnRef"] = "SF001",
            ["vnp_Amount"] = "50000000"
        };

        var dataA = VnPayHelper.BuildSignedDataString(paramsA);
        var dataB = VnPayHelper.BuildSignedDataString(paramsB);

        Assert.Equal(dataA, dataB);
        Assert.Equal(
            "vnp_Amount=50000000&vnp_OrderInfo=Thanh+toan+goi+tap&vnp_TxnRef=SF001",
            dataA);
    }

    [Fact]
    public void BuildPaymentUrl_SetsSpecParametersAndValidSignature()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
        var config = new VnPayConfig(TestTmnCode, TestSecret, TestBaseUrl, TestReturnUrl);
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = Guid.NewGuid(),
            PlanKind = SubscriptionKind.Hv,
            OriginalAmountVnd = 1_000_000m,
            DiscountAmountVnd = 150_000m,
            FinalAmountVnd = 850_000m,
            VnpTxnRef = "SF261222160000ABCD1234",
            ExpiresAt = nowUtc.AddMinutes(15)
        };

        var url = VnPayHelper.BuildPaymentUrl(config, invoice, "127.0.0.1", nowUtc);

        Assert.StartsWith(TestBaseUrl + "?", url, StringComparison.Ordinal);
        var parsed = ParseQuery(url);

        Assert.Equal("2.1.0", parsed["vnp_Version"]);
        Assert.Equal("pay", parsed["vnp_Command"]);
        Assert.Equal(TestTmnCode, parsed["vnp_TmnCode"]);
        Assert.Equal("85000000", parsed["vnp_Amount"]);
        Assert.Equal("VND", parsed["vnp_CurrCode"]);
        Assert.Equal(invoice.VnpTxnRef, parsed["vnp_TxnRef"]);
        Assert.Equal("other", parsed["vnp_OrderType"]);
        Assert.Equal("vn", parsed["vnp_Locale"]);
        Assert.Equal(TestReturnUrl, parsed["vnp_ReturnUrl"]);
        Assert.Equal("127.0.0.1", parsed["vnp_IpAddr"]);
        Assert.Equal("20261222160000", parsed["vnp_CreateDate"]);
        Assert.Equal("20261222161500", parsed["vnp_ExpireDate"]);
        Assert.Equal(128, parsed["vnp_SecureHash"].Length);
        Assert.True(VnPayHelper.VerifySignature(parsed, TestSecret));
    }

    [Fact]
    public void VerifySignature_TamperedAmountOrKeyOrSecret_ReturnsFalse()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
        var config = new VnPayConfig(TestTmnCode, TestSecret, TestBaseUrl, TestReturnUrl);
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = Guid.NewGuid(),
            PlanKind = SubscriptionKind.Hv,
            FinalAmountVnd = 500_000m,
            VnpTxnRef = "SF261222160000TAMPER01"
        };

        var url = VnPayHelper.BuildPaymentUrl(config, invoice, "127.0.0.1", nowUtc);
        var parsed = ParseQuery(url);

        Assert.True(VnPayHelper.VerifySignature(parsed, TestSecret));

        var tamperedAmount = new Dictionary<string, string>(parsed) { ["vnp_Amount"] = "100" };
        Assert.False(VnPayHelper.VerifySignature(tamperedAmount, TestSecret));

        var tamperedExtraKey = new Dictionary<string, string>(parsed) { ["vnp_ResponseCode"] = "00" };
        Assert.False(VnPayHelper.VerifySignature(tamperedExtraKey, TestSecret));

        Assert.False(VnPayHelper.VerifySignature(parsed, "WRONG_SECRET"));
        Assert.False(VnPayHelper.VerifySignature(parsed, ""));
    }

    private static Dictionary<string, string> ParseQuery(string url)
    {
        var queryStart = url.IndexOf('?', StringComparison.Ordinal);
        var query = url[(queryStart + 1)..];
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=', StringComparison.Ordinal);
            var key = WebUtility.UrlDecode(pair[..idx]);
            var value = WebUtility.UrlDecode(pair[(idx + 1)..]);
            result[key] = value;
        }

        return result;
    }
}
