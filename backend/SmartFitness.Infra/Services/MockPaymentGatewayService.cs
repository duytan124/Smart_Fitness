using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.External;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class MockPaymentGatewayService(
    SmartFitnessDbContext dbContext,
    VnPayOptions vnPayOptions,
    IOrderPaymentService orderPaymentService,
    IMockVnPayStore mockVnPayStore,
    IEventLogService eventLogService) : IMockPaymentGatewayService
{
    public async Task<MockPaymentSessionDto> GetSessionAsync(
        IDictionary<string, string> queryParams,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(queryParams);

        var txnRef = GetParam(queryParams, "vnp_TxnRef");
        var returnUrl = GetParam(queryParams, "vnp_ReturnUrl") ?? vnPayOptions.ReturnUrl;

        if (!VnPayHelper.VerifySignature(queryParams, vnPayOptions.HashSecret))
        {
            return new MockPaymentSessionDto(
                SignatureValid: false,
                OrderId: null,
                VnpTxnRef: txnRef,
                MemberName: null,
                PlanName: null,
                PromotionCode: null,
                OriginalAmountVnd: 0m,
                DiscountAmountVnd: 0m,
                FinalAmountVnd: 0m,
                InvoiceStatus: null,
                ExpiresAt: null,
                ReturnUrl: returnUrl,
                Message: "Chữ ký giao dịch gửi tới cổng thanh toán giả lập không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(txnRef))
        {
            return new MockPaymentSessionDto(
                SignatureValid: true,
                OrderId: null,
                VnpTxnRef: null,
                MemberName: null,
                PlanName: null,
                PromotionCode: null,
                OriginalAmountVnd: 0m,
                DiscountAmountVnd: 0m,
                FinalAmountVnd: 0m,
                InvoiceStatus: null,
                ExpiresAt: null,
                ReturnUrl: returnUrl,
                Message: "Thiếu mã tham chiếu đơn hàng.");
        }

        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .Include(i => i.Member)
            .Include(i => i.MembershipPlan)
            .Include(i => i.PtPackage)
            .Include(i => i.Promotion)
            .FirstOrDefaultAsync(i => i.VnpTxnRef == txnRef.Trim(), ct);

        if (invoice is null)
        {
            return new MockPaymentSessionDto(
                SignatureValid: true,
                OrderId: null,
                VnpTxnRef: txnRef,
                MemberName: null,
                PlanName: null,
                PromotionCode: null,
                OriginalAmountVnd: 0m,
                DiscountAmountVnd: 0m,
                FinalAmountVnd: 0m,
                InvoiceStatus: null,
                ExpiresAt: null,
                ReturnUrl: returnUrl,
                Message: "Không tìm thấy hóa đơn trên hệ thống.");
        }

        var planName = invoice.MembershipPlan?.Name ?? invoice.PtPackage?.Name ?? "Gói tập Smart Fitness";
        var statusMessage = invoice.Status switch
        {
            InvoiceStatus.Paid => "Đơn hàng này đã được thanh toán trước đó.",
            InvoiceStatus.Expired => "Đơn hàng đã quá thời hạn thanh toán (15 phút).",
            InvoiceStatus.Failed => "Đơn hàng trước đó ở trạng thái thất bại.",
            _ => "Sẵn sàng thực hiện giao dịch giả lập."
        };

        return new MockPaymentSessionDto(
            SignatureValid: true,
            OrderId: invoice.Id,
            VnpTxnRef: invoice.VnpTxnRef,
            MemberName: invoice.Member?.FullName,
            PlanName: planName,
            PromotionCode: invoice.Promotion?.Code,
            OriginalAmountVnd: invoice.OriginalAmountVnd,
            DiscountAmountVnd: invoice.DiscountAmountVnd,
            FinalAmountVnd: invoice.FinalAmountVnd,
            InvoiceStatus: invoice.Status.ToString(),
            ExpiresAt: invoice.ExpiresAt,
            ReturnUrl: ResolveSafeReturnUrl(returnUrl),
            Message: statusMessage);
    }

    public async Task<CompleteMockPaymentResponse> CompletePaymentAsync(
        CompleteMockPaymentRequest request,
        string? clientIp = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parameters = new Dictionary<string, string>(
            request.Params ?? new Dictionary<string, string>(),
            StringComparer.Ordinal);

        if (!VnPayHelper.VerifySignature(parameters, vnPayOptions.HashSecret))
        {
            throw new DomainException(
                "INVALID_VNPAY_SIGNATURE",
                "Chữ ký yêu cầu thanh toán giả lập không hợp lệ.",
                400);
        }

        var txnRef = GetParam(parameters, "vnp_TxnRef")?.Trim();
        if (string.IsNullOrWhiteSpace(txnRef))
        {
            throw new DomainException("MISSING_TXN_REF", "Thiếu mã tham chiếu giao dịch (vnp_TxnRef).", 400);
        }

        var receivedTmn = GetParam(parameters, "vnp_TmnCode")?.Trim();
        if (!string.IsNullOrWhiteSpace(receivedTmn) &&
            !string.Equals(receivedTmn, vnPayOptions.TmnCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("INVALID_TMN_CODE", "Mã TmnCode không khớp cấu hình.", 400);
        }

        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.VnpTxnRef == txnRef, ct)
            ?? throw new DomainException("ORDER_NOT_FOUND", "Không tìm thấy hóa đơn thanh toán.", 404);

        var expectedMinor = VnPayHelper.ToVnPayAmount(invoice.FinalAmountVnd);
        var rawAmount = GetParam(parameters, "vnp_Amount")?.Trim();
        if (!long.TryParse(rawAmount, NumberStyles.Integer, CultureInfo.InvariantCulture, out var receivedMinor) ||
            receivedMinor != expectedMinor)
        {
            throw new DomainException("VNPAY_AMOUNT_MISMATCH", "Số tiền thanh toán không khớp với hóa đơn.", 400);
        }

        var nowUtc = VietnamTime.NowUtc;
        if (invoice.Status == InvoiceStatus.Pending && invoice.ExpiresAt <= nowUtc)
        {
            throw new DomainException("ORDER_EXPIRED", "Đơn hàng đã hết hạn thanh toán (15 phút).", 400);
        }

        var (responseCode, transactionStatus, outcomeMessage) = MapOutcome(request.Outcome);
        var bankCode = NormalizeBankCode(request.BankCode);
        var cardType = bankCode == "VNPAYQR" ? "QRCODE" : bankCode == "VISA" ? "INTERNATIONAL" : "ATM";
        var transactionNo = !string.IsNullOrWhiteSpace(invoice.VnpTransactionNo)
            ? invoice.VnpTransactionNo!
            : GenerateMockTransactionNo(nowUtc);
        var orderInfo = GetParam(parameters, "vnp_OrderInfo") ?? $"Thanh toan don hang {invoice.VnpTxnRef}";

        var callbackParams = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Amount"] = expectedMinor.ToString(CultureInfo.InvariantCulture),
            ["vnp_BankCode"] = bankCode,
            ["vnp_BankTranNo"] = transactionNo,
            ["vnp_CardType"] = cardType,
            ["vnp_OrderInfo"] = orderInfo,
            ["vnp_PayDate"] = VnPayHelper.FormatVnPayTimestamp(nowUtc),
            ["vnp_ResponseCode"] = responseCode,
            ["vnp_TmnCode"] = vnPayOptions.TmnCode,
            ["vnp_TransactionNo"] = transactionNo,
            ["vnp_TransactionStatus"] = transactionStatus,
            ["vnp_TxnRef"] = invoice.VnpTxnRef
        };

        var signData = VnPayHelper.BuildSignedDataString(callbackParams);
        var secureHash = VnPayHelper.ComputeHmacSha512(signData, vnPayOptions.HashSecret);
        callbackParams["vnp_SecureHash"] = secureHash;

        // Lưu kết quả giả lập để QueryDR (/sync hoặc Hangfire job) trả đúng kết quả khi test trễ IPN
        mockVnPayStore.RecordResult(
            invoice.VnpTxnRef,
            new VnPayQueryDrResult(
                RequestSucceeded: true,
                IsPaid: responseCode == "00" && transactionStatus == "00",
                ResponseCode: responseCode,
                TransactionStatus: transactionStatus,
                TransactionNo: transactionNo,
                AmountVnd: invoice.FinalAmountVnd,
                Message: outcomeMessage));

        string? ipnRspCode = null;
        if (request.SendIpnImmediately)
        {
            var ipnResult = await orderPaymentService.ProcessVnPayIpnAsync(callbackParams, clientIp, ct);
            ipnRspCode = ipnResult.RspCode;
        }

        await eventLogService.LogAsync(
            actorId: invoice.MemberId,
            actorRole: "MockGateway",
            action: "MOCK_GATEWAY_PROCESSED",
            entity: "invoices",
            entityId: invoice.Id.ToString(),
            metadata: new
            {
                invoiceId = invoice.Id,
                vnpTxnRef = invoice.VnpTxnRef,
                outcome = request.Outcome,
                bankCode,
                vnpResponseCode = responseCode,
                vnpTransactionStatus = transactionStatus,
                vnpTransactionNo = transactionNo,
                ipnDispatched = request.SendIpnImmediately,
                ipnRspCode
            },
            ipAddress: clientIp,
            ct: ct);

        var safeReturnUrl = ResolveSafeReturnUrl(GetParam(parameters, "vnp_ReturnUrl"));
        var separator = safeReturnUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var redirectUrl = $"{safeReturnUrl}{separator}{signData}&vnp_SecureHash={secureHash}";

        return new CompleteMockPaymentResponse(
            VnpTxnRef: invoice.VnpTxnRef,
            VnpResponseCode: responseCode,
            VnpTransactionStatus: transactionStatus,
            VnpTransactionNo: transactionNo,
            IpnDispatched: request.SendIpnImmediately,
            IpnRspCode: ipnRspCode,
            RedirectUrl: redirectUrl,
            Message: outcomeMessage);
    }

    private string ResolveSafeReturnUrl(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return vnPayOptions.ReturnUrl;
        }

        if (Uri.TryCreate(candidate.Trim(), UriKind.Absolute, out var candidateUri) &&
            Uri.TryCreate(vnPayOptions.ReturnUrl, UriKind.Absolute, out var configuredUri) &&
            string.Equals(candidateUri.Scheme, configuredUri.Scheme, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(candidateUri.Host, configuredUri.Host, StringComparison.OrdinalIgnoreCase) &&
            candidateUri.Port == configuredUri.Port)
        {
            return candidate.Trim();
        }

        return vnPayOptions.ReturnUrl;
    }

    private static (string ResponseCode, string TransactionStatus, string Message) MapOutcome(string? outcome)
    {
        return outcome?.Trim().ToUpperInvariant() switch
        {
            "SUCCESS" => ("00", "00", "Thanh toán giả lập thành công."),
            "CANCELLED" or "CANCEL" => ("24", "02", "Khách hàng đã hủy giao dịch trên cổng giả lập."),
            "INSUFFICIENTFUNDS" or "INSUFFICIENT" => ("51", "02", "Tài khoản không đủ số dư để thực hiện giao dịch."),
            _ => ("99", "02", "Giao dịch giả lập thất bại (lỗi hệ thống cổng thanh toán).")
        };
    }

    private static string NormalizeBankCode(string? rawBankCode)
    {
        var code = rawBankCode?.Trim().ToUpperInvariant();
        return code is "NCB" or "VNPAYQR" or "VISA" or "EWALLET" ? code : "NCB";
    }

    private static string GenerateMockTransactionNo(DateTimeOffset nowUtc)
    {
        var vn = VietnamTime.ToVietnamTime(nowUtc);
        var rand = Convert.ToHexString(RandomNumberGenerator.GetBytes(2));
        return $"MOCK{vn:yyMMddHHmmss}{rand}";
    }

    private static string? GetParam(IDictionary<string, string> dict, string key)
    {
        foreach (var kvp in dict)
        {
            if (string.Equals(kvp.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrEmpty(kvp.Value) ? null : kvp.Value;
            }
        }

        return null;
    }
}
