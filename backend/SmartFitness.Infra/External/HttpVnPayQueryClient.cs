using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Services;

namespace SmartFitness.Infra.External;

public sealed class HttpVnPayQueryClient(
    IHttpClientFactory httpClientFactory,
    VnPayOptions vnPayOptions,
    ILogger<HttpVnPayQueryClient> logger) : IVnPayQueryClient
{
    public const string HttpClientName = "VnPayQuery";

    public async Task<VnPayQueryDrResult> QueryTransactionAsync(
        Invoice invoice,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        if (!vnPayOptions.IsConfigured() || string.IsNullOrWhiteSpace(vnPayOptions.QueryUrl))
        {
            return new VnPayQueryDrResult(
                RequestSucceeded: false,
                IsPaid: false,
                ResponseCode: null,
                TransactionStatus: null,
                TransactionNo: null,
                AmountVnd: null,
                Message: "VNPay QueryDR chưa được cấu hình.");
        }

        var nowUtc = VietnamTime.NowUtc;
        var requestId = Guid.NewGuid().ToString("N");
        var transactionDate = VnPayHelper.FormatVnPayTimestamp(invoice.CreatedAt);
        var createDate = VnPayHelper.FormatVnPayTimestamp(nowUtc);
        const string ipAddr = "127.0.0.1";
        var orderInfo = $"Truy van don hang {invoice.VnpTxnRef}";

        var checksum = VnPayHelper.BuildQueryDrChecksum(
            requestId,
            vnPayOptions.TmnCode,
            invoice.VnpTxnRef,
            transactionDate,
            createDate,
            ipAddr,
            orderInfo,
            vnPayOptions.HashSecret);

        var payload = new Dictionary<string, string>
        {
            ["vnp_RequestId"] = requestId,
            ["vnp_Version"] = VnPayHelper.Version,
            ["vnp_Command"] = VnPayHelper.QueryDrCommand,
            ["vnp_TmnCode"] = vnPayOptions.TmnCode,
            ["vnp_TxnRef"] = invoice.VnpTxnRef,
            ["vnp_OrderInfo"] = orderInfo,
            ["vnp_TransactionDate"] = transactionDate,
            ["vnp_CreateDate"] = createDate,
            ["vnp_IpAddr"] = ipAddr,
            ["vnp_SecureHash"] = checksum
        };

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.PostAsJsonAsync(vnPayOptions.QueryUrl, payload, ct);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "VNPay QueryDR trả về HTTP {StatusCode} cho đơn {VnpTxnRef}.",
                    (int)response.StatusCode,
                    invoice.VnpTxnRef);

                return new VnPayQueryDrResult(
                    RequestSucceeded: false,
                    IsPaid: false,
                    ResponseCode: null,
                    TransactionStatus: null,
                    TransactionNo: null,
                    AmountVnd: null,
                    Message: $"HTTP {(int)response.StatusCode}");
            }

            var rawBody = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;

            var responseCode = TryGetString(root, "vnp_ResponseCode");
            var transactionStatus = TryGetString(root, "vnp_TransactionStatus");
            var transactionNo = TryGetString(root, "vnp_TransactionNo");
            var message = TryGetString(root, "vnp_Message");
            var amountRaw = TryGetString(root, "vnp_Amount");

            decimal? amountVnd = null;
            if (long.TryParse(amountRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amountMinor))
            {
                amountVnd = amountMinor / 100m;
            }

            var isPaid = string.Equals(responseCode, "00", StringComparison.Ordinal) &&
                         string.Equals(transactionStatus, "00", StringComparison.Ordinal);

            return new VnPayQueryDrResult(
                RequestSucceeded: true,
                IsPaid: isPaid,
                ResponseCode: responseCode,
                TransactionStatus: transactionStatus,
                TransactionNo: transactionNo,
                AmountVnd: amountVnd,
                Message: message);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(
                ex,
                "Lỗi khi gọi VNPay QueryDR cho đơn {VnpTxnRef}.",
                invoice.VnpTxnRef);

            return new VnPayQueryDrResult(
                RequestSucceeded: false,
                IsPaid: false,
                ResponseCode: null,
                TransactionStatus: null,
                TransactionNo: null,
                AmountVnd: null,
                Message: "Không thể kết nối tới cổng truy vấn VNPay.");
        }
    }

    private static string? TryGetString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var prop))
        {
            return null;
        }

        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Number => prop.GetRawText(),
            _ => null
        };
    }
}
