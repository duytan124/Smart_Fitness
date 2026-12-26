using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class OrderPaymentService(
    SmartFitnessDbContext dbContext,
    VnPayOptions vnPayOptions,
    IEventLogService eventLogService,
    INotificationService? notificationService = null,
    IVnPayQueryClient? vnPayQueryClient = null) : IOrderPaymentService
{
    public async Task<CreateOrderResponse> CreateVnPayOrderAsync(
        Guid memberId,
        CreateOrderRequest request,
        string clientIp,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!vnPayOptions.IsConfigured())
        {
            throw new DomainException(
                "VNPAY_NOT_CONFIGURED",
                "Cổng thanh toán VNPay chưa được cấu hình đầy đủ.",
                503);
        }

        var member = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct)
            ?? throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy hội viên.", 404);

        var planKind = ParsePlanKind(request.PlanKind);
        var nowUtc = VietnamTime.NowUtc;

        MembershipPlan? membershipPlan = null;
        PtPackage? ptPackage = null;
        PtProfile? assignedPtProfile = null;
        string? assignedPtName = null;
        decimal originalAmountVnd;

        if (planKind == SubscriptionKind.Hv)
        {
            if (!request.MembershipPlanId.HasValue)
            {
                throw new DomainException(
                    "MEMBERSHIP_PLAN_REQUIRED",
                    "Vui lòng chọn gói hội viên cần thanh toán.",
                    400);
            }

            membershipPlan = await dbContext.MembershipPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.MembershipPlanId.Value, ct)
                ?? throw new DomainException("PLAN_NOT_FOUND", "Không tìm thấy gói hội viên.", 404);

            if (membershipPlan.IsDiscontinued)
            {
                throw new DomainException(
                    "PLAN_DISCONTINUED",
                    "Gói hội viên này đã ngừng bán. Vui lòng chọn gói khác.",
                    400);
            }

            originalAmountVnd = membershipPlan.PriceVnd;
        }
        else
        {
            if (!request.PtPackageId.HasValue)
            {
                throw new DomainException(
                    "PT_PACKAGE_REQUIRED",
                    "Vui lòng chọn gói PT cần thanh toán.",
                    400);
            }

            if (!request.AssignedPtId.HasValue)
            {
                throw new DomainException(
                    "ASSIGNED_PT_REQUIRED",
                    "Vui lòng chọn huấn luyện viên phụ trách gói PT.",
                    400);
            }

            ptPackage = await dbContext.PtPackages
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.PtPackageId.Value, ct)
                ?? throw new DomainException("PT_PACKAGE_NOT_FOUND", "Không tìm thấy gói PT.", 404);

            if (ptPackage.IsDiscontinued)
            {
                throw new DomainException(
                    "PT_PACKAGE_DISCONTINUED",
                    "Gói PT này đã ngừng bán. Vui lòng chọn gói khác.",
                    400);
            }

            assignedPtProfile = await dbContext.PtProfiles
                .AsNoTracking()
                .Include(pt => pt.User)
                .FirstOrDefaultAsync(pt => pt.UserId == request.AssignedPtId.Value, ct);

            if (assignedPtProfile is null ||
                !assignedPtProfile.IsActive ||
                assignedPtProfile.User is null ||
                assignedPtProfile.User.Role != UserRole.PT ||
                assignedPtProfile.User.IsLocked)
            {
                throw new DomainException(
                    "PT_NOT_AVAILABLE",
                    "Huấn luyện viên được chọn hiện không khả dụng.",
                    400);
            }

            assignedPtName = assignedPtProfile.User.FullName;

            var activePtSubs = await dbContext.Subscriptions
                .AsNoTracking()
                .Where(s =>
                    s.MemberId == memberId &&
                    s.Kind == SubscriptionKind.Pt &&
                    s.Status == SubscriptionRecordStatus.Active &&
                    s.EndAt > nowUtc)
                .ToListAsync(ct);

            foreach (var activeSub in activePtSubs)
            {
                var remaining = activeSub.TotalSessions.HasValue
                    ? Math.Max(0, activeSub.TotalSessions.Value - activeSub.UsedSessions - activeSub.HeldSessions)
                    : 0;
                PricingAndSubscriptionRules.EnsureCanPurchasePtPackage(
                    activeSub.AssignedPtId,
                    remaining,
                    assignedPtProfile.UserId);
            }

            originalAmountVnd = ptPackage.PriceVnd;
        }

        Promotion? promotion = null;
        var discountAmountVnd = 0m;
        var finalAmountVnd = originalAmountVnd;

        if (!string.IsNullOrWhiteSpace(request.PromotionCode))
        {
            var normalizedCode = request.PromotionCode.Trim().ToUpperInvariant();
            promotion = await dbContext.Promotions
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Code == normalizedCode, ct)
                ?? throw new DomainException(
                    "PROMOTION_NOT_FOUND",
                    "Không tìm thấy mã khuyến mãi đã nhập.",
                    404);

            var pricing = PricingAndSubscriptionRules.CalculateDiscount(originalAmountVnd, promotion, nowUtc);
            discountAmountVnd = pricing.DiscountAmountVnd;
            finalAmountVnd = pricing.FinalAmountVnd;

            await MemberVoucherHelper.ValidateMemberVoucherAsync(dbContext, promotion.Id, member.Id, ct);
        }

        if (finalAmountVnd <= 0m)
        {
            throw new DomainException(
                "VNPAY_AMOUNT_INVALID",
                "Số tiền thanh toán qua VNPay phải lớn hơn 0 VNĐ. Vui lòng liên hệ quầy lễ tân để hỗ trợ đơn 0 VNĐ.",
                400);
        }

        var vnpTxnRef = await GenerateUniqueTxnRefAsync(nowUtc, ct);
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PlanKind = planKind,
            MembershipPlanId = membershipPlan?.Id,
            PtPackageId = ptPackage?.Id,
            AssignedPtId = assignedPtProfile?.UserId,
            SellerPtId = assignedPtProfile?.UserId,
            PromotionId = promotion?.Id,
            OriginalAmountVnd = originalAmountVnd,
            DiscountAmountVnd = discountAmountVnd,
            FinalAmountVnd = finalAmountVnd,
            PaymentMethod = PaymentMethod.VnPay,
            Status = InvoiceStatus.Pending,
            VnpTxnRef = vnpTxnRef,
            QueryDrAttempts = 0,
            ExpiresAt = nowUtc.AddMinutes(VnPayHelper.DefaultExpiryMinutes),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.Invoices.Add(invoice);
        await dbContext.SaveChangesAsync(ct);

        var paymentUrl = VnPayHelper.BuildPaymentUrl(vnPayOptions.ToConfig(), invoice, clientIp, nowUtc);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: nameof(UserRole.Member),
            action: "ORDER_CREATED",
            entity: "invoices",
            entityId: invoice.Id.ToString(),
            metadata: new
            {
                invoiceId = invoice.Id,
                vnpTxnRef = invoice.VnpTxnRef,
                planKind = invoice.PlanKind.ToString(),
                membershipPlanId = invoice.MembershipPlanId,
                ptPackageId = invoice.PtPackageId,
                assignedPtId = invoice.AssignedPtId,
                promotionCode = promotion?.Code,
                originalAmountVnd = invoice.OriginalAmountVnd,
                discountAmountVnd = invoice.DiscountAmountVnd,
                finalAmountVnd = invoice.FinalAmountVnd,
                expiresAt = invoice.ExpiresAt
            },
            ipAddress: clientIp,
            ct: ct);

        var planName = membershipPlan?.Name ?? ptPackage?.Name;
        var dto = MapInvoice(invoice, planName, assignedPtName, promotion?.Code);
        return new CreateOrderResponse(dto, paymentUrl);
    }

    /// <summary>
    /// CHỈ ĐỌC trạng thái hóa đơn từ CSDL để hiển thị cho người dùng (BR-11).
    /// Tuyệt đối KHÔNG cập nhật Invoice hoặc kích hoạt Subscription tại đây.
    /// </summary>
    public Task<VnPayReturnResultDto> ProcessVnPayReturnAsync(
        IDictionary<string, string> queryParams,
        CancellationToken ct = default) =>
        ProcessVnPayReturnAsync(queryParams, allowSandboxFallback: false, ct);

    /// <summary>
    /// CHỈ ĐỌC trạng thái hóa đơn từ CSDL để hiển thị cho người dùng (BR-11).
    /// Tuyệt đối KHÔNG cập nhật Invoice hoặc kích hoạt Subscription tại đây.
    /// </summary>
    public async Task<VnPayReturnResultDto> ProcessVnPayReturnAsync(
        IDictionary<string, string> queryParams,
        bool allowSandboxFallback,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(queryParams);

        var txnRef = GetQueryValue(queryParams, "vnp_TxnRef");
        var responseCode = GetQueryValue(queryParams, "vnp_ResponseCode");
        var amountVnd = TryParseVnPayAmountVnd(GetQueryValue(queryParams, "vnp_Amount"));

        if (!VnPayHelper.VerifySignature(queryParams, vnPayOptions.HashSecret))
        {
            return new VnPayReturnResultDto(
                SignatureValid: false,
                OrderId: null,
                VnpTxnRef: txnRef,
                InvoiceStatus: null,
                VnpResponseCode: responseCode,
                AmountVnd: amountVnd,
                Message: "Chữ ký xác thực từ VNPay không hợp lệ. Vui lòng liên hệ quầy lễ tân nếu tài khoản đã bị trừ tiền.");
        }

        if (string.IsNullOrWhiteSpace(txnRef))
        {
            return new VnPayReturnResultDto(
                SignatureValid: true,
                OrderId: null,
                VnpTxnRef: null,
                InvoiceStatus: null,
                VnpResponseCode: responseCode,
                AmountVnd: amountVnd,
                Message: "Thiếu mã tham chiếu giao dịch từ VNPay.");
        }

        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.VnpTxnRef == txnRef, ct);

        if (invoice is null)
        {
            return new VnPayReturnResultDto(
                SignatureValid: true,
                OrderId: null,
                VnpTxnRef: txnRef,
                InvoiceStatus: null,
                VnpResponseCode: responseCode,
                AmountVnd: amountVnd,
                Message: "Không tìm thấy hóa đơn tương ứng với giao dịch này.");
        }

        var sandboxFallbackAvailable = CanOfferSandboxFallback(queryParams, invoice, allowSandboxFallback);
        var message = invoice.Status switch
        {
            InvoiceStatus.Paid => "Thanh toán thành công. Gói tập của bạn đã được kích hoạt.",
            InvoiceStatus.Failed => "Giao dịch thanh toán không thành công hoặc đã bị hủy.",
            InvoiceStatus.Expired => "Đơn hàng đã quá thời hạn thanh toán.",
            _ => "Hệ thống đã tiếp nhận phản hồi từ VNPay và đang chờ xác nhận IPN chính thức. Gói tập sẽ được kích hoạt tự động sau khi xác nhận."
        };
        string? syncNote = null;
        if (sandboxFallbackAvailable && invoice.Status == InvoiceStatus.Expired)
        {
            syncNote = "Đơn hàng đã quá hạn chờ IPN trên hệ thống, nhưng phản hồi có chữ ký VNPay Sandbox đã thanh toán thành công (00). Bạn có thể xác nhận kích hoạt bên dưới.";
        }

        return new VnPayReturnResultDto(
            SignatureValid: true,
            OrderId: invoice.Id,
            VnpTxnRef: invoice.VnpTxnRef,
            InvoiceStatus: invoice.Status.ToString(),
            VnpResponseCode: responseCode ?? invoice.VnpResponseCode,
            AmountVnd: invoice.FinalAmountVnd,
            Message: message,
            SandboxFallbackAvailable: sandboxFallbackAvailable,
            SyncNote: syncNote);
    }

    /// <summary>
    /// Chủ động đối soát Server-to-Server (QueryDR) theo đơn hàng khi người dùng quay về từ VNPay.
    /// </summary>
    public async Task<VnPayReturnResultDto> SyncVnPayOrderFromReturnAsync(
        IDictionary<string, string> queryParams,
        bool allowSandboxFallback,
        string? clientIp = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(queryParams);

        var initial = await ProcessVnPayReturnAsync(queryParams, allowSandboxFallback, ct);
        if (!initial.SignatureValid || string.IsNullOrWhiteSpace(initial.VnpTxnRef) || initial.OrderId is null)
        {
            return initial;
        }

        if (string.Equals(initial.InvoiceStatus, nameof(InvoiceStatus.Paid), StringComparison.Ordinal))
        {
            return initial;
        }

        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == initial.OrderId.Value, ct);
        if (invoice is null)
        {
            return initial;
        }

        string? syncNote = initial.SyncNote;
        if (invoice.Status is InvoiceStatus.Pending or InvoiceStatus.Expired &&
            vnPayQueryClient is not null)
        {
            var qdr = await vnPayQueryClient.QueryTransactionAsync(invoice, ct);
            if (qdr.RequestSucceeded && qdr.IsPaid)
            {
                await ConfirmPaidInvoiceFromQueryDrAsync(
                    invoice.VnpTxnRef,
                    qdr.TransactionNo,
                    qdr.ResponseCode,
                    qdr.AmountVnd,
                    ct);

                var updated = await dbContext.Invoices
                    .AsNoTracking()
                    .FirstOrDefaultAsync(i => i.Id == invoice.Id, ct);

                if (updated is not null && updated.Status == InvoiceStatus.Paid)
                {
                    return new VnPayReturnResultDto(
                        SignatureValid: true,
                        OrderId: updated.Id,
                        VnpTxnRef: updated.VnpTxnRef,
                        InvoiceStatus: updated.Status.ToString(),
                        VnpResponseCode: initial.VnpResponseCode ?? updated.VnpResponseCode,
                        AmountVnd: updated.FinalAmountVnd,
                        Message: "Đã đối soát thành công qua VNPay QueryDR. Gói tập của bạn đã được kích hoạt.",
                        SandboxFallbackAvailable: false,
                        SyncNote: null);
                }
            }
            else
            {
                var qdrDetail = !string.IsNullOrWhiteSpace(qdr.Message)
                    ? qdr.Message
                    : !string.IsNullOrWhiteSpace(qdr.ResponseCode)
                        ? $"Mã {qdr.ResponseCode}"
                        : "không có phản hồi";
                syncNote =
                    $"Chưa nhận được webhook IPN từ VNPay (tunnel IPN chưa hoạt động hoặc chưa khớp trên cổng VNPay) và VNPay QueryDR phản hồi: {qdrDetail}.";
            }
        }
        else if (vnPayQueryClient is null)
        {
            syncNote ??= "Chưa nhận được webhook IPN từ VNPay.";
        }

        var refreshed = await ProcessVnPayReturnAsync(queryParams, allowSandboxFallback, ct);
        return refreshed with
        {
            SyncNote = syncNote ?? refreshed.SyncNote
        };
    }

    /// <summary>
    /// Chỉ dùng trong môi trường Development/Sandbox khi VNPay không gọi được IPN về localhost:
    /// xác thực đầy đủ chữ ký HMAC-SHA512 của VNPay rồi mới kích hoạt idempotent.
    /// </summary>
    public async Task<VnPayReturnResultDto> ConfirmSandboxOrderFromSignedReturnAsync(
        IDictionary<string, string> queryParams,
        bool isDevelopment,
        string? clientIp = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(queryParams);

        if (!isDevelopment)
        {
            throw new DomainException(
                "SANDBOX_CONFIRM_FORBIDDEN",
                "Chức năng xác nhận từ phản hồi trình duyệt chỉ khả dụng ở môi trường Development.",
                403);
        }

        var txnRef = GetQueryValue(queryParams, "vnp_TxnRef")?.Trim();
        var responseCode = GetQueryValue(queryParams, "vnp_ResponseCode")?.Trim();
        var transactionStatus = GetQueryValue(queryParams, "vnp_TransactionStatus")?.Trim();
        var transactionNo = GetQueryValue(queryParams, "vnp_TransactionNo")?.Trim();
        var amountRaw = GetQueryValue(queryParams, "vnp_Amount")?.Trim();
        var receivedTmnCode = GetQueryValue(queryParams, "vnp_TmnCode")?.Trim();

        if (!VnPayHelper.VerifySignature(queryParams, vnPayOptions.HashSecret))
        {
            await eventLogService.LogAsync(
                actorId: null,
                actorRole: "VNPay",
                action: "VNPAY_SANDBOX_INVALID_SIGNATURE",
                entity: "invoices",
                entityId: txnRef,
                metadata: new
                {
                    vnpTxnRef = txnRef,
                    vnpResponseCode = responseCode,
                    vnpTransactionStatus = transactionStatus
                },
                ipAddress: clientIp,
                ct: ct);

            throw new DomainException(
                "INVALID_VNPAY_SIGNATURE",
                "Chữ ký xác thực từ VNPay không hợp lệ.",
                400);
        }

        if (string.IsNullOrWhiteSpace(txnRef))
        {
            throw new DomainException("MISSING_TXN_REF", "Thiếu mã tham chiếu giao dịch từ VNPay.", 400);
        }

        if (!string.IsNullOrWhiteSpace(receivedTmnCode) &&
            !string.Equals(receivedTmnCode, vnPayOptions.TmnCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("INVALID_TMN_CODE", "Mã website VNPay (TmnCode) không khớp cấu hình.", 400);
        }

        if (!string.Equals(responseCode, "00", StringComparison.Ordinal) ||
            !string.Equals(transactionStatus, "00", StringComparison.Ordinal))
        {
            throw new DomainException(
                "VNPAY_PAYMENT_NOT_SUCCESS",
                "Giao dịch VNPay chưa ở trạng thái thành công (00).",
                400);
        }

        if (!long.TryParse(amountRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amountMinor))
        {
            throw new DomainException("INVALID_AMOUNT", "Số tiền phản hồi từ VNPay không hợp lệ.", 400);
        }

        var ipnResult = await ProcessVerifiedTransactionAsync(
            vnpTxnRef: txnRef,
            vnpAmountMinor: amountMinor,
            vnpResponseCode: responseCode,
            vnpTransactionStatus: transactionStatus,
            vnpTransactionNo: transactionNo,
            source: "SandboxSignedReturn",
            clientIp: clientIp,
            ct: ct);

        if (string.Equals(ipnResult.RspCode, "01", StringComparison.Ordinal))
        {
            throw new DomainException("ORDER_NOT_FOUND", "Không tìm thấy hóa đơn tương ứng.", 404);
        }

        if (string.Equals(ipnResult.RspCode, "04", StringComparison.Ordinal))
        {
            throw new DomainException(
                "VNPAY_AMOUNT_MISMATCH",
                "Số tiền giao dịch từ VNPay không khớp với hóa đơn.",
                400);
        }

        var confirmed = await dbContext.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.VnpTxnRef == txnRef, ct)
            ?? throw new DomainException("ORDER_NOT_FOUND", "Không tìm thấy hóa đơn tương ứng.", 404);

        return new VnPayReturnResultDto(
            SignatureValid: true,
            OrderId: confirmed.Id,
            VnpTxnRef: confirmed.VnpTxnRef,
            InvoiceStatus: confirmed.Status.ToString(),
            VnpResponseCode: responseCode ?? confirmed.VnpResponseCode,
            AmountVnd: confirmed.FinalAmountVnd,
            Message: "Đã xác nhận thanh toán bằng chữ ký VNPay (Sandbox Dev). Gói tập của bạn đã được kích hoạt.",
            SandboxFallbackAvailable: false,
            SyncNote: null);
    }

    /// <summary>
    /// Webhook IPN từ VNPay: xác thực HMAC-SHA512 và kích hoạt gói bất biến (idempotent) trong transaction (BR-11, BR-31).
    /// </summary>
    public async Task<VnPayIpnResponse> ProcessVnPayIpnAsync(
        IDictionary<string, string> queryParams,
        string? clientIp = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(queryParams);

        var txnRef = GetQueryValue(queryParams, "vnp_TxnRef");
        var responseCode = GetQueryValue(queryParams, "vnp_ResponseCode");
        var transactionStatus = GetQueryValue(queryParams, "vnp_TransactionStatus");
        var transactionNo = GetQueryValue(queryParams, "vnp_TransactionNo");
        var amountRaw = GetQueryValue(queryParams, "vnp_Amount");

        if (!VnPayHelper.VerifySignature(queryParams, vnPayOptions.HashSecret))
        {
            await eventLogService.LogAsync(
                actorId: null,
                actorRole: "VNPay",
                action: "VNPAY_IPN_INVALID_SIGNATURE",
                entity: "invoices",
                entityId: txnRef,
                metadata: new
                {
                    vnpTxnRef = txnRef,
                    vnpResponseCode = responseCode,
                    vnpTransactionStatus = transactionStatus
                },
                ipAddress: clientIp,
                ct: ct);

            return new VnPayIpnResponse("97", "Invalid signature");
        }

        var receivedTmnCode = GetQueryValue(queryParams, "vnp_TmnCode");
        if (vnPayOptions.IsConfigured() &&
            !string.IsNullOrWhiteSpace(receivedTmnCode) &&
            !string.Equals(receivedTmnCode.Trim(), vnPayOptions.TmnCode, StringComparison.OrdinalIgnoreCase))
        {
            return new VnPayIpnResponse("97", "Invalid TmnCode");
        }

        if (string.IsNullOrWhiteSpace(txnRef))
        {
            return new VnPayIpnResponse("01", "Order not found");
        }

        long? amountMinor = null;
        if (long.TryParse(amountRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedMinor))
        {
            amountMinor = parsedMinor;
        }

        return await ProcessVerifiedTransactionAsync(
            vnpTxnRef: txnRef.Trim(),
            vnpAmountMinor: amountMinor,
            vnpResponseCode: responseCode,
            vnpTransactionStatus: transactionStatus,
            vnpTransactionNo: transactionNo,
            source: "IPN",
            clientIp: clientIp,
            ct: ct);
    }

    public async Task<VnPayIpnResponse> ConfirmPaidInvoiceFromQueryDrAsync(
        string vnpTxnRef,
        string? vnpTransactionNo,
        string? vnpResponseCode,
        decimal? verifiedAmountVnd,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(vnpTxnRef))
        {
            return new VnPayIpnResponse("01", "Order not found");
        }

        long? amountMinor = verifiedAmountVnd.HasValue
            ? VnPayHelper.ToVnPayAmount(verifiedAmountVnd.Value)
            : null;

        return await ProcessVerifiedTransactionAsync(
            vnpTxnRef: vnpTxnRef.Trim(),
            vnpAmountMinor: amountMinor,
            vnpResponseCode: string.IsNullOrWhiteSpace(vnpResponseCode) ? "00" : vnpResponseCode,
            vnpTransactionStatus: "00",
            vnpTransactionNo: vnpTransactionNo,
            source: "QueryDR",
            clientIp: null,
            ct: ct);
    }

    public async Task<InvoiceDto> GetOrderAsync(
        Guid orderId,
        Guid requesterId,
        bool isAdminOrStaff,
        CancellationToken ct = default)
    {
        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .Include(i => i.MembershipPlan)
            .Include(i => i.PtPackage)
            .Include(i => i.Promotion)
            .FirstOrDefaultAsync(i => i.Id == orderId, ct)
            ?? throw new DomainException("ORDER_NOT_FOUND", "Không tìm thấy hóa đơn.", 404);

        if (!isAdminOrStaff && invoice.MemberId != requesterId)
        {
            throw new DomainException("FORBIDDEN", "Bạn không có quyền xem hóa đơn này.", 403);
        }

        string? assignedPtName = null;
        if (invoice.AssignedPtId.HasValue)
        {
            assignedPtName = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == invoice.AssignedPtId.Value)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync(ct);
        }

        var planName = invoice.MembershipPlan?.Name ?? invoice.PtPackage?.Name;
        return MapInvoice(invoice, planName, assignedPtName, invoice.Promotion?.Code);
    }

    public async Task<IReadOnlyList<InvoiceDto>> ListMemberInvoicesAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var invoices = await dbContext.Invoices
            .AsNoTracking()
            .Include(i => i.MembershipPlan)
            .Include(i => i.PtPackage)
            .Include(i => i.Promotion)
            .Where(i => i.MemberId == memberId)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(ct);

        var ptIds = invoices
            .Where(i => i.AssignedPtId.HasValue)
            .Select(i => i.AssignedPtId!.Value)
            .Distinct()
            .ToList();

        var ptNameMap = ptIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await dbContext.Users
                .AsNoTracking()
                .Where(u => ptIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        return invoices
            .Select(i =>
            {
                string? ptName = null;
                if (i.AssignedPtId.HasValue && ptNameMap.TryGetValue(i.AssignedPtId.Value, out var name))
                {
                    ptName = name;
                }

                return MapInvoice(i, i.MembershipPlan?.Name ?? i.PtPackage?.Name, ptName, i.Promotion?.Code);
            })
            .ToList();
    }

    private async Task<VnPayIpnResponse> ProcessVerifiedTransactionAsync(
        string vnpTxnRef,
        long? vnpAmountMinor,
        string? vnpResponseCode,
        string? vnpTransactionStatus,
        string? vnpTransactionNo,
        string source,
        string? clientIp,
        CancellationToken ct)
    {
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            Invoice? invoice;
            if (isRelational)
            {
                invoice = await dbContext.Invoices
                    .FromSqlInterpolated($"SELECT * FROM invoices WHERE vnp_txn_ref = {vnpTxnRef} FOR UPDATE")
                    .FirstOrDefaultAsync(ct);
            }
            else
            {
                invoice = await dbContext.Invoices
                    .FirstOrDefaultAsync(i => i.VnpTxnRef == vnpTxnRef, ct);
            }

            if (invoice is null)
            {
                if (transaction is not null)
                {
                    await transaction.RollbackAsync(ct);
                }
                return new VnPayIpnResponse("01", "Order not found");
            }

            var expectedAmountMinor = VnPayHelper.ToVnPayAmount(invoice.FinalAmountVnd);
            if (!vnpAmountMinor.HasValue || vnpAmountMinor.Value != expectedAmountMinor)
            {
                await eventLogService.LogAsync(
                    actorId: null,
                    actorRole: "VNPay",
                    action: "VNPAY_AMOUNT_MISMATCH",
                    entity: "invoices",
                    entityId: invoice.Id.ToString(),
                    metadata: new
                    {
                        invoiceId = invoice.Id,
                        vnpTxnRef = invoice.VnpTxnRef,
                        source,
                        expectedAmountMinor,
                        receivedAmountMinor = vnpAmountMinor
                    },
                    ipAddress: clientIp,
                    ct: ct);

                if (transaction is not null)
                {
                    await transaction.CommitAsync(ct);
                }
                return new VnPayIpnResponse("04", "Invalid amount");
            }

            // Hóa đơn đã Paid hoặc đã Failed là bất biến (BR-11, BR-31)
            if (invoice.Status is InvoiceStatus.Paid or InvoiceStatus.Failed)
            {
                if (transaction is not null)
                {
                    await transaction.CommitAsync(ct);
                }
                return new VnPayIpnResponse("02", "Order already confirmed");
            }

            var nowUtc = VietnamTime.NowUtc;
            var isSuccess = string.Equals(vnpResponseCode, "00", StringComparison.Ordinal) &&
                            string.Equals(vnpTransactionStatus, "00", StringComparison.Ordinal);

            if (isSuccess)
            {
                if (invoice.PromotionId.HasValue)
                {
                    if (isRelational)
                    {
                        await dbContext.Database.ExecuteSqlInterpolatedAsync(
                            $"SELECT 1 FROM promotions WHERE id = {invoice.PromotionId.Value} FOR UPDATE",
                            ct);
                    }

                    var promotion = await dbContext.Promotions
                        .FirstOrDefaultAsync(p => p.Id == invoice.PromotionId.Value, ct);
                    if (promotion is not null)
                    {
                        if (promotion.MaxUses.HasValue && promotion.UsedCount >= promotion.MaxUses.Value)
                        {
                            invoice.Status = InvoiceStatus.Failed;
                            invoice.VnpResponseCode = "PROMO_EXHAUSTED";
                            invoice.UpdatedAt = nowUtc;
                            await dbContext.SaveChangesAsync(ct);
                            if (transaction is not null)
                            {
                                await transaction.CommitAsync(ct);
                            }
                            return new VnPayIpnResponse("02", "Promotion usage limit exceeded");
                        }

                        var existingVoucher = await dbContext.MemberVouchers
                            .FirstOrDefaultAsync(
                                v => v.PromotionId == promotion.Id && v.MemberId == invoice.MemberId,
                                ct);
                        if (existingVoucher is not null && existingVoucher.IsUsed && existingVoucher.InvoiceId != invoice.Id)
                        {
                            invoice.Status = InvoiceStatus.Failed;
                            invoice.VnpResponseCode = "VOUCHER_USED";
                            invoice.UpdatedAt = nowUtc;
                            await dbContext.SaveChangesAsync(ct);
                            if (transaction is not null)
                            {
                                await transaction.CommitAsync(ct);
                            }
                            return new VnPayIpnResponse("02", "Member voucher already used");
                        }

                        promotion.UsedCount += 1;
                        promotion.UpdatedAt = nowUtc;
                    }

                    await MemberVoucherHelper.MarkRedeemedIfPresentAsync(
                        dbContext,
                        invoice.PromotionId.Value,
                        invoice.MemberId,
                        invoice.Id,
                        nowUtc,
                        ct);
                }

                invoice.Status = InvoiceStatus.Paid;
                invoice.PaidAt = nowUtc;
                invoice.VnpTransactionNo = Truncate(vnpTransactionNo, 64);
                invoice.VnpResponseCode = Truncate(vnpResponseCode, 16);
                invoice.UpdatedAt = nowUtc;

                var activation = await ActivateSubscriptionForPaidInvoiceAsync(invoice, nowUtc, ct);

                await dbContext.SaveChangesAsync(ct);

                await eventLogService.LogAsync(
                    actorId: invoice.MemberId,
                    actorRole: "VNPay",
                    action: source switch
                    {
                        "QueryDR" => "VNPAY_QUERYDR_CONFIRMED",
                        "SandboxSignedReturn" => "VNPAY_SANDBOX_CONFIRMED",
                        _ => "VNPAY_PAYMENT_CONFIRMED"
                    },
                    entity: "invoices",
                    entityId: invoice.Id.ToString(),
                    metadata: new
                    {
                        invoiceId = invoice.Id,
                        vnpTxnRef = invoice.VnpTxnRef,
                        source,
                        vnpTransactionNo = invoice.VnpTransactionNo,
                        vnpResponseCode = invoice.VnpResponseCode,
                        finalAmountVnd = invoice.FinalAmountVnd,
                        subscriptionId = activation.Subscription.Id,
                        planKind = invoice.PlanKind.ToString(),
                        subscriptionEndAt = activation.Subscription.EndAt,
                        commissionRateSnapshot = activation.Subscription.CommissionRateSnapshot,
                        commissionAmountVnd = activation.CommissionAmountVnd
                    },
                    ipAddress: clientIp,
                    ct: ct);

                if (transaction is not null)
                {
                    await transaction.CommitAsync(ct);
                }

                await TryNotifyAsync(
                    invoice.MemberId,
                    NotificationType.System,
                    "Thanh toán VNPay thành công",
                    $"Gói tập của bạn đã được kích hoạt (hiệu lực tới {VietnamTime.FormatDate(activation.Subscription.EndAt)}).",
                    "/member/plans",
                    ct);

                if (invoice.PlanKind == SubscriptionKind.Pt && activation.Subscription.AssignedPtId.HasValue)
                {
                    await TryNotifyAsync(
                        activation.Subscription.AssignedPtId.Value,
                        NotificationType.System,
                        "Học viên mới đăng ký gói PT",
                        "Một hội viên vừa thanh toán trực tuyến VNPay gói PT với bạn.",
                        "/pt/members",
                        ct);
                }

                return new VnPayIpnResponse("00", "Confirm Success");
            }

            if (invoice.Status == InvoiceStatus.Pending)
            {
                invoice.Status = InvoiceStatus.Failed;
                invoice.VnpResponseCode = Truncate(vnpResponseCode, 16);
                invoice.VnpTransactionNo = Truncate(vnpTransactionNo, 64);
                invoice.UpdatedAt = nowUtc;

                await dbContext.SaveChangesAsync(ct);

                await eventLogService.LogAsync(
                    actorId: invoice.MemberId,
                    actorRole: "VNPay",
                    action: "VNPAY_PAYMENT_FAILED",
                    entity: "invoices",
                    entityId: invoice.Id.ToString(),
                    metadata: new
                    {
                        invoiceId = invoice.Id,
                        vnpTxnRef = invoice.VnpTxnRef,
                        source,
                        vnpResponseCode = invoice.VnpResponseCode,
                        vnpTransactionStatus
                    },
                    ipAddress: clientIp,
                    ct: ct);
            }

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }
            return new VnPayIpnResponse("00", "Confirm Success");
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(ct);
            }
            throw;
        }
    }

    private async Task<(Subscription Subscription, decimal CommissionAmountVnd)> ActivateSubscriptionForPaidInvoiceAsync(
        Invoice invoice,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        if (invoice.PlanKind == SubscriptionKind.Hv)
        {
            var plan = await dbContext.MembershipPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == invoice.MembershipPlanId, ct)
                ?? throw new DomainException("PLAN_NOT_FOUND", "Không tìm thấy gói hội viên để kích hoạt.", 404);

            var existingEnds = await dbContext.Subscriptions
                .AsNoTracking()
                .Where(s =>
                    s.MemberId == invoice.MemberId &&
                    s.Kind == SubscriptionKind.Hv &&
                    s.Status == SubscriptionRecordStatus.Active &&
                    s.EndAt > nowUtc)
                .Select(s => s.EndAt)
                .ToListAsync(ct);

            DateTimeOffset? maxActiveEndAt = existingEnds.Count > 0 ? existingEnds.Max() : null;

            var hvSub = SubscriptionActivationHelper.BuildHvSubscription(
                invoice,
                plan,
                maxActiveEndAt,
                nowUtc);

            dbContext.Subscriptions.Add(hvSub);
            return (hvSub, 0m);
        }

        var ptPackage = await dbContext.PtPackages
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == invoice.PtPackageId, ct)
            ?? throw new DomainException("PT_PACKAGE_NOT_FOUND", "Không tìm thấy gói PT để kích hoạt.", 404);

        var assignedPtId = invoice.AssignedPtId
            ?? throw new DomainException("ASSIGNED_PT_REQUIRED", "Hóa đơn gói PT thiếu huấn luyện viên phụ trách.", 400);

        var ptProfile = await dbContext.PtProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(pt => pt.UserId == assignedPtId, ct)
            ?? throw new DomainException("PT_NOT_FOUND", "Không tìm thấy hồ sơ huấn luyện viên.", 404);

        var ptSub = SubscriptionActivationHelper.BuildPtSubscription(
            invoice,
            ptPackage,
            ptProfile,
            nowUtc);

        var commissionAmountVnd = SubscriptionActivationHelper.CalculateCommissionAmountVnd(
            invoice.FinalAmountVnd,
            ptSub.CommissionRateSnapshot);

        dbContext.Subscriptions.Add(ptSub);
        return (ptSub, commissionAmountVnd);
    }

    private async Task TryNotifyAsync(
        Guid userId,
        NotificationType type,
        string title,
        string body,
        string deepLink,
        CancellationToken ct)
    {
        if (notificationService is null || userId == Guid.Empty)
        {
            return;
        }

        try
        {
            await notificationService.CreateAndDispatchAsync(userId, type, title, body, deepLink, dedupeKey: null, ct: ct);
        }
        catch
        {
            // Không làm gián đoạn phản hồi Webhook IPN gửi về VNPay.
        }
    }

    private async Task<string> GenerateUniqueTxnRefAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        var vnTime = VietnamTime.ToVietnamTime(nowUtc);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
            var candidate = $"SF{vnTime:yyMMddHHmmss}{suffix}";
            var exists = await dbContext.Invoices.AnyAsync(i => i.VnpTxnRef == candidate, ct);
            if (!exists)
            {
                return candidate;
            }
        }

        return $"SF{Guid.NewGuid():N}"[..32].ToUpperInvariant();
    }

    private static SubscriptionKind ParsePlanKind(string raw)
    {
        if (Enum.TryParse<SubscriptionKind>(raw?.Trim(), ignoreCase: true, out var kind))
        {
            return kind;
        }

        throw new DomainException(
            "INVALID_PLAN_KIND",
            "Loại gói không hợp lệ. Chỉ chấp nhận Hv hoặc Pt.",
            400);
    }

    private bool CanOfferSandboxFallback(
        IDictionary<string, string> queryParams,
        Invoice invoice,
        bool allowSandboxFallback)
    {
        if (!allowSandboxFallback || invoice.Status is not (InvoiceStatus.Pending or InvoiceStatus.Expired))
        {
            return false;
        }

        var responseCode = GetQueryValue(queryParams, "vnp_ResponseCode")?.Trim();
        var transactionStatus = GetQueryValue(queryParams, "vnp_TransactionStatus")?.Trim();
        if (!string.Equals(responseCode, "00", StringComparison.Ordinal) ||
            !string.Equals(transactionStatus, "00", StringComparison.Ordinal))
        {
            return false;
        }

        var receivedTmnCode = GetQueryValue(queryParams, "vnp_TmnCode")?.Trim();
        if (!string.IsNullOrWhiteSpace(receivedTmnCode) &&
            !string.Equals(receivedTmnCode, vnPayOptions.TmnCode, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var amountRaw = GetQueryValue(queryParams, "vnp_Amount")?.Trim();
        return long.TryParse(amountRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minor) &&
               minor == VnPayHelper.ToVnPayAmount(invoice.FinalAmountVnd);
    }

    private static string? GetQueryValue(IDictionary<string, string> queryParams, string key)
    {
        foreach (var kvp in queryParams)
        {
            if (string.Equals(kvp.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrEmpty(kvp.Value) ? null : kvp.Value;
            }
        }

        return null;
    }

    private static decimal? TryParseVnPayAmountVnd(string? raw)
    {
        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minor))
        {
            return minor / 100m;
        }

        return null;
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static InvoiceDto MapInvoice(
        Invoice i,
        string? planName,
        string? assignedPtName,
        string? promotionCode) => new(
        Id: i.Id,
        MemberId: i.MemberId,
        PlanKind: i.PlanKind.ToString(),
        MembershipPlanId: i.MembershipPlanId,
        PtPackageId: i.PtPackageId,
        PlanName: planName,
        AssignedPtId: i.AssignedPtId,
        AssignedPtName: assignedPtName,
        SellerPtId: i.SellerPtId,
        PromotionId: i.PromotionId,
        PromotionCode: promotionCode,
        OriginalAmountVnd: i.OriginalAmountVnd,
        DiscountAmountVnd: i.DiscountAmountVnd,
        FinalAmountVnd: i.FinalAmountVnd,
        PaymentMethod: i.PaymentMethod.ToString(),
        Status: i.Status.ToString(),
        VnpTxnRef: i.VnpTxnRef,
        VnpTransactionNo: i.VnpTransactionNo,
        VnpResponseCode: i.VnpResponseCode,
        StaffId: i.StaffId,
        QueryDrAttempts: i.QueryDrAttempts,
        LastQueryDrAt: i.LastQueryDrAt,
        PaidAt: i.PaidAt,
        ExpiresAt: i.ExpiresAt,
        CreatedAt: i.CreatedAt,
        UpdatedAt: i.UpdatedAt);
}
