using System.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.BackgroundJobs;
using SmartFitness.Infra.External;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class VnPayIpnIdempotencyTests
{
    private const string TestTmnCode = "SANDBOX01";
    private const string TestHashSecret = "TEST_VNPAY_SECRET_FOR_IPN_TESTS_ONLY";

    private sealed class NoOpEmailSender : IEmailSender
    {
        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class StubWebPushClient : IWebPushClient
    {
        public string? VapidPublicKey => null;

        public Task SendAsync(
            PushSubscriptionRecord sub,
            string title,
            string body,
            string? deepLink,
            CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeVnPayQueryClient : IVnPayQueryClient
    {
        public Func<Invoice, VnPayQueryDrResult> Handler { get; set; } = _ =>
            new VnPayQueryDrResult(false, false, null, null, null, null, "not configured");

        public int CallCount { get; private set; }

        public Task<VnPayQueryDrResult> QueryTransactionAsync(Invoice invoice, CancellationToken ct = default)
        {
            CallCount++;
            return Task.FromResult(Handler(invoice));
        }
    }

    private static (SmartFitnessDbContext Db, OrderPaymentService Service, VnPayOptions Options) CreateFixture()
    {
        var dbOptions = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"vnpay_tests_{Guid.NewGuid():N}")
            .Options;

        var db = new SmartFitnessDbContext(dbOptions);
        var options = new VnPayOptions
        {
            TmnCode = TestTmnCode,
            HashSecret = TestHashSecret,
            BaseUrl = VnPayOptions.DefaultSandboxBaseUrl,
            QueryUrl = VnPayOptions.DefaultSandboxQueryUrl,
            ReturnUrl = VnPayOptions.DefaultReturnUrl,
            IpnUrl = VnPayOptions.DefaultIpnUrl
        };
        var eventLogService = new EventLogService(db);
        var service = new OrderPaymentService(db, options, eventLogService);
        return (db, service, options);
    }

    private static async Task<(User Member, User Pt, PtProfile PtProfile, MembershipPlan HvPlan, PtPackage PtPkg, Promotion Promo)> SeedCatalogAsync(
        SmartFitnessDbContext db,
        DateTimeOffset nowUtc)
    {
        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = "member@test.local",
            FullName = "Hội Viên Kiểm Thử",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt = new User
        {
            Id = Guid.NewGuid(),
            Email = "pt@test.local",
            FullName = "HLV Kiểm Thử",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var ptProfile = new PtProfile
        {
            UserId = pt.Id,
            Tier = PtTier.Senior,
            BaseSalaryVnd = 8_000_000m,
            SessionRateVnd = 250_000m,
            CommissionPercent = 10m,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var hvPlan = new MembershipPlan
        {
            Id = Guid.NewGuid(),
            Name = "Gói 1 tháng",
            DurationDays = 30,
            DurationMonths = 1,
            PriceVnd = 1_000_000m,
            IsDiscontinued = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var ptPkg = new PtPackage
        {
            Id = Guid.NewGuid(),
            Name = "Gói PT 10 buổi",
            TotalSessions = 10,
            ValidityDays = 60,
            PriceVnd = 5_000_000m,
            CommissionPercentOverride = 12m,
            IsDiscontinued = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var promo = new Promotion
        {
            Id = Guid.NewGuid(),
            Code = "GIAM10",
            Name = "Giảm 10%",
            DiscountType = DiscountType.Percent,
            DiscountValue = 10m,
            MaxUses = 10,
            UsedCount = 0,
            ValidFrom = nowUtc.AddDays(-1),
            ValidTo = nowUtc.AddDays(30),
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(member, pt);
        db.PtProfiles.Add(ptProfile);
        db.MembershipPlans.Add(hvPlan);
        db.PtPackages.Add(ptPkg);
        db.Promotions.Add(promo);
        await db.SaveChangesAsync();

        return (member, pt, ptProfile, hvPlan, ptPkg, promo);
    }

    private static Dictionary<string, string> BuildSignedCallbackParams(
        string vnpTxnRef,
        decimal amountVnd,
        string responseCode = "00",
        string transactionStatus = "00",
        string transactionNo = "14567890",
        string hashSecret = TestHashSecret)
    {
        var query = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_TmnCode"] = TestTmnCode,
            ["vnp_Amount"] = VnPayHelper.ToVnPayAmount(amountVnd).ToString(),
            ["vnp_BankCode"] = "NCB",
            ["vnp_OrderInfo"] = $"Thanh toan don hang {vnpTxnRef}",
            ["vnp_ResponseCode"] = responseCode,
            ["vnp_TransactionStatus"] = transactionStatus,
            ["vnp_TransactionNo"] = transactionNo,
            ["vnp_TxnRef"] = vnpTxnRef
        };

        var signData = VnPayHelper.BuildSignedDataString(query);
        query["vnp_SecureHash"] = VnPayHelper.ComputeHmacSha512(signData, hashSecret);
        return query;
    }

    [Fact]
    public async Task ReturnUrlBeforeIpn_WithCode00_DoesNotActivateSubscriptionOrMarkPaid()
    {
        var (db, service, _) = CreateFixture();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        var order = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Hv", MembershipPlanId: seed.HvPlan.Id, PromotionCode: "GIAM10"),
            "127.0.0.1");

        var returnParams = BuildSignedCallbackParams(order.Invoice.VnpTxnRef, order.Invoice.FinalAmountVnd, "00", "00");
        var returnResult = await service.ProcessVnPayReturnAsync(returnParams);

        Assert.True(returnResult.SignatureValid);
        Assert.Equal("Pending", returnResult.InvoiceStatus);
        Assert.Contains("IPN", returnResult.Message);

        var invoiceInDb = await db.Invoices.SingleAsync(i => i.Id == order.Invoice.Id);
        Assert.Equal(InvoiceStatus.Pending, invoiceInDb.Status);
        Assert.Null(invoiceInDb.PaidAt);
        Assert.Empty(await db.Subscriptions.ToListAsync());

        var promoInDb = await db.Promotions.SingleAsync(p => p.Id == seed.Promo.Id);
        Assert.Equal(0, promoInDb.UsedCount);
    }

    [Fact]
    public async Task Ipn_InvalidSignature_Returns97AndLeavesInvoicePendingWithoutLeakingSecret()
    {
        var (db, service, _) = CreateFixture();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        var order = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Hv", MembershipPlanId: seed.HvPlan.Id),
            "127.0.0.1");

        var badParams = BuildSignedCallbackParams(
            order.Invoice.VnpTxnRef,
            order.Invoice.FinalAmountVnd,
            hashSecret: "WRONG_SECRET");

        var ipn = await service.ProcessVnPayIpnAsync(badParams, "1.2.3.4");

        Assert.Equal("97", ipn.RspCode);

        var invoiceInDb = await db.Invoices.SingleAsync(i => i.Id == order.Invoice.Id);
        Assert.Equal(InvoiceStatus.Pending, invoiceInDb.Status);
        Assert.Empty(await db.Subscriptions.ToListAsync());

        var logs = await db.EventLogs.Where(l => l.Action == "VNPAY_IPN_INVALID_SIGNATURE").ToListAsync();
        Assert.Single(logs);
        Assert.DoesNotContain(TestHashSecret, logs[0].MetadataJson);
        Assert.DoesNotContain(badParams["vnp_SecureHash"], logs[0].MetadataJson);
    }

    [Fact]
    public async Task Ipn_MismatchedAmount_Returns04AndLeavesInvoicePending()
    {
        var (db, service, _) = CreateFixture();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        var order = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Hv", MembershipPlanId: seed.HvPlan.Id),
            "127.0.0.1");

        var wrongAmountParams = BuildSignedCallbackParams(order.Invoice.VnpTxnRef, 1_000m);
        var ipn = await service.ProcessVnPayIpnAsync(wrongAmountParams);

        Assert.Equal("04", ipn.RspCode);

        var invoiceInDb = await db.Invoices.SingleAsync(i => i.Id == order.Invoice.Id);
        Assert.Equal(InvoiceStatus.Pending, invoiceInDb.Status);
        Assert.Empty(await db.Subscriptions.ToListAsync());
    }

    [Fact]
    public async Task Ipn_ValidPtPayment_ActivatesWithCommissionOnDiscountedFinalAmountAndStacksHv()
    {
        var (db, service, _) = CreateFixture();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        // Pre-existing active HV subscription ending in 10 days -> should stack +30 days
        var existingEnd = nowUtc.AddDays(10);
        db.Subscriptions.Add(new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Hv,
            MembershipPlanId = seed.HvPlan.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-20),
            EndAt = existingEnd,
            CreatedAt = nowUtc.AddDays(-20),
            UpdatedAt = nowUtc.AddDays(-20)
        });
        await db.SaveChangesAsync();

        // 1. HV Order with 10% promo
        var hvOrder = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Hv", MembershipPlanId: seed.HvPlan.Id, PromotionCode: "GIAM10"),
            "127.0.0.1");
        Assert.Equal(900_000m, hvOrder.Invoice.FinalAmountVnd);

        var hvIpn = await service.ProcessVnPayIpnAsync(
            BuildSignedCallbackParams(hvOrder.Invoice.VnpTxnRef, 900_000m, transactionNo: "TXN_HV_01"));
        Assert.Equal("00", hvIpn.RspCode);

        var stackedHv = await db.Subscriptions
            .Where(s => s.InvoiceId == hvOrder.Invoice.Id)
            .SingleAsync();
        Assert.Equal(existingEnd.AddDays(30), stackedHv.EndAt);

        // 2. PT Order with 10% promo: 5,000,000 -> 4,500,000; commission override 12% on 4,500,000 = 540,000
        var ptOrder = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest(
                "Pt",
                PtPackageId: seed.PtPkg.Id,
                AssignedPtId: seed.Pt.Id,
                PromotionCode: "GIAM10"),
            "127.0.0.1");
        Assert.Equal(4_500_000m, ptOrder.Invoice.FinalAmountVnd);

        var ptIpn = await service.ProcessVnPayIpnAsync(
            BuildSignedCallbackParams(ptOrder.Invoice.VnpTxnRef, 4_500_000m, transactionNo: "TXN_PT_01"));
        Assert.Equal("00", ptIpn.RspCode);

        var ptSub = await db.Subscriptions
            .Where(s => s.InvoiceId == ptOrder.Invoice.Id)
            .SingleAsync();
        Assert.Equal(seed.Pt.Id, ptSub.AssignedPtId);
        Assert.Equal(seed.Pt.Id, ptSub.SellerPtId);
        Assert.Equal(12m, ptSub.CommissionRateSnapshot);
        Assert.Equal(10, ptSub.TotalSessions);
        Assert.Equal(540_000m, SubscriptionActivationHelper.CalculateCommissionAmountVnd(
            ptOrder.Invoice.FinalAmountVnd, ptSub.CommissionRateSnapshot));

        var promoInDb = await db.Promotions.SingleAsync(p => p.Id == seed.Promo.Id);
        Assert.Equal(2, promoInDb.UsedCount);
    }

    [Fact]
    public async Task Ipn_RepeatedThreeTimes_Returns02AndNeverDuplicatesDaysOrPromoUsage()
    {
        var (db, service, _) = CreateFixture();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        var order = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Hv", MembershipPlanId: seed.HvPlan.Id, PromotionCode: "GIAM10"),
            "127.0.0.1");

        var validParams = BuildSignedCallbackParams(order.Invoice.VnpTxnRef, order.Invoice.FinalAmountVnd);

        var first = await service.ProcessVnPayIpnAsync(validParams);
        var second = await service.ProcessVnPayIpnAsync(validParams);
        var third = await service.ProcessVnPayIpnAsync(validParams);

        Assert.Equal("00", first.RspCode);
        Assert.Equal("02", second.RspCode);
        Assert.Equal("02", third.RspCode);

        var subs = await db.Subscriptions.Where(s => s.MemberId == seed.Member.Id).ToListAsync();
        Assert.Single(subs);

        var promoInDb = await db.Promotions.SingleAsync(p => p.Id == seed.Promo.Id);
        Assert.Equal(1, promoInDb.UsedCount);

        var invoiceInDb = await db.Invoices.SingleAsync(i => i.Id == order.Invoice.Id);
        Assert.Equal(InvoiceStatus.Paid, invoiceInDb.Status);
    }

    [Fact]
    public async Task CreatePtOrder_ConflictingActivePt_Throws409()
    {
        var (db, service, _) = CreateFixture();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        var otherPtId = Guid.NewGuid();
        db.Subscriptions.Add(new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = seed.PtPkg.Id,
            AssignedPtId = otherPtId,
            TotalSessions = 10,
            UsedSessions = 2,
            HeldSessions = 0,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddDays(30),
            CreatedAt = nowUtc.AddDays(-5),
            UpdatedAt = nowUtc.AddDays(-5)
        });
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.CreateVnPayOrderAsync(
                seed.Member.Id,
                new CreateOrderRequest("Pt", PtPackageId: seed.PtPkg.Id, AssignedPtId: seed.Pt.Id),
                "127.0.0.1"));

        Assert.Equal("PT_PACKAGE_CONFLICT", ex.Code);
        Assert.Equal(409, ex.StatusCode);
    }

    [Fact]
    public async Task QueryDrJob_ConfirmsStuckOrderAndStopsAfterThreeFailedAttempts()
    {
        var (db, service, _) = CreateFixture();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        var stuckSuccess = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = seed.HvPlan.Id,
            OriginalAmountVnd = 1_000_000m,
            DiscountAmountVnd = 0m,
            FinalAmountVnd = 1_000_000m,
            PaymentMethod = PaymentMethod.VnPay,
            Status = InvoiceStatus.Pending,
            VnpTxnRef = "SF_STUCK_OK",
            QueryDrAttempts = 0,
            ExpiresAt = nowUtc.AddMinutes(10),
            CreatedAt = nowUtc.AddMinutes(-5),
            UpdatedAt = nowUtc.AddMinutes(-5)
        };

        var stuckFailing = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = seed.HvPlan.Id,
            OriginalAmountVnd = 1_000_000m,
            DiscountAmountVnd = 0m,
            FinalAmountVnd = 1_000_000m,
            PaymentMethod = PaymentMethod.VnPay,
            Status = InvoiceStatus.Pending,
            VnpTxnRef = "SF_STUCK_FAIL",
            QueryDrAttempts = 0,
            ExpiresAt = nowUtc.AddMinutes(10),
            CreatedAt = nowUtc.AddMinutes(-5),
            UpdatedAt = nowUtc.AddMinutes(-5)
        };

        db.Invoices.AddRange(stuckSuccess, stuckFailing);
        await db.SaveChangesAsync();

        var fakeClient = new FakeVnPayQueryClient
        {
            Handler = inv => inv.VnpTxnRef == "SF_STUCK_OK"
                ? new VnPayQueryDrResult(true, true, "00", "00", "QDR_TXN_01", 1_000_000m, "OK")
                : new VnPayQueryDrResult(false, false, null, null, null, null, "Timeout")
        };

        var job = new VnPayBackgroundJobs(
            db,
            fakeClient,
            service,
            new EventLogService(db),
            NullLogger<VnPayBackgroundJobs>.Instance);

        var confirmedRun1 = await job.QueryPendingVnPayOrdersAsync();
        await job.QueryPendingVnPayOrdersAsync();
        await job.QueryPendingVnPayOrdersAsync();
        var callsAfterThreeRuns = fakeClient.CallCount;
        await job.QueryPendingVnPayOrdersAsync();

        Assert.Equal(1, confirmedRun1);
        Assert.Equal(callsAfterThreeRuns, fakeClient.CallCount); // stopped after 3 attempts

        var okInDb = await db.Invoices.SingleAsync(i => i.Id == stuckSuccess.Id);
        Assert.Equal(InvoiceStatus.Paid, okInDb.Status);
        Assert.Equal("QDR_TXN_01", okInDb.VnpTransactionNo);
        Assert.Single(await db.Subscriptions.Where(s => s.InvoiceId == stuckSuccess.Id).ToListAsync());

        var failInDb = await db.Invoices.SingleAsync(i => i.Id == stuckFailing.Id);
        Assert.Equal(InvoiceStatus.Pending, failInDb.Status);
        Assert.Equal(3, failInDb.QueryDrAttempts);
    }

    [Fact]
    public async Task ExpirePendingInvoicesJob_ExpiresOnlyOverduePendingWithoutTouchingPaid()
    {
        var (db, service, _) = CreateFixture();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        var overduePending = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = seed.HvPlan.Id,
            OriginalAmountVnd = 1_000_000m,
            FinalAmountVnd = 1_000_000m,
            PaymentMethod = PaymentMethod.VnPay,
            Status = InvoiceStatus.Pending,
            VnpTxnRef = "SF_OVERDUE_01",
            ExpiresAt = nowUtc.AddMinutes(-1),
            CreatedAt = nowUtc.AddMinutes(-20),
            UpdatedAt = nowUtc.AddMinutes(-20)
        };

        var activePending = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = seed.HvPlan.Id,
            OriginalAmountVnd = 1_000_000m,
            FinalAmountVnd = 1_000_000m,
            PaymentMethod = PaymentMethod.VnPay,
            Status = InvoiceStatus.Pending,
            VnpTxnRef = "SF_ACTIVE_01",
            ExpiresAt = nowUtc.AddMinutes(10),
            CreatedAt = nowUtc.AddMinutes(-2),
            UpdatedAt = nowUtc.AddMinutes(-2)
        };

        var overduePaid = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = seed.HvPlan.Id,
            OriginalAmountVnd = 1_000_000m,
            FinalAmountVnd = 1_000_000m,
            PaymentMethod = PaymentMethod.VnPay,
            Status = InvoiceStatus.Paid,
            VnpTxnRef = "SF_PAID_01",
            PaidAt = nowUtc.AddMinutes(-10),
            ExpiresAt = nowUtc.AddMinutes(-1),
            CreatedAt = nowUtc.AddMinutes(-20),
            UpdatedAt = nowUtc.AddMinutes(-10)
        };

        db.Invoices.AddRange(overduePending, activePending, overduePaid);
        await db.SaveChangesAsync();

        var job = new VnPayBackgroundJobs(
            db,
            new FakeVnPayQueryClient(),
            service,
            new EventLogService(db),
            NullLogger<VnPayBackgroundJobs>.Instance);

        var expiredCount = await job.ExpirePendingInvoicesAsync();

        Assert.Equal(1, expiredCount);
        Assert.Equal(InvoiceStatus.Expired, (await db.Invoices.SingleAsync(i => i.Id == overduePending.Id)).Status);
        Assert.Equal(InvoiceStatus.Pending, (await db.Invoices.SingleAsync(i => i.Id == activePending.Id)).Status);
        Assert.Equal(InvoiceStatus.Paid, (await db.Invoices.SingleAsync(i => i.Id == overduePaid.Id)).Status);
    }

    [Fact]
    public async Task SyncVnPayOrderFromReturn_WhenQueryDrConfirmsPaid_ActivatesSubscriptionImmediately()
    {
        var dbOptions = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"vnpay_sync_qdr_{Guid.NewGuid():N}")
            .Options;
        await using var db = new SmartFitnessDbContext(dbOptions);

        var options = new VnPayOptions
        {
            TmnCode = TestTmnCode,
            HashSecret = TestHashSecret,
            BaseUrl = VnPayOptions.DefaultSandboxBaseUrl,
            QueryUrl = VnPayOptions.DefaultSandboxQueryUrl,
            ReturnUrl = VnPayOptions.DefaultReturnUrl,
            IpnUrl = VnPayOptions.DefaultIpnUrl
        };
        var eventLogService = new EventLogService(db);
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        var fakeClient = new FakeVnPayQueryClient();
        var service = new OrderPaymentService(db, options, eventLogService, notificationService: null, fakeClient);

        var order = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Pt", PtPackageId: seed.PtPkg.Id, AssignedPtId: seed.Pt.Id, PromotionCode: "GIAM10"),
            "127.0.0.1");

        fakeClient.Handler = inv => new VnPayQueryDrResult(
            RequestSucceeded: true,
            IsPaid: true,
            ResponseCode: "00",
            TransactionStatus: "00",
            TransactionNo: "QDR_SYNC_01",
            AmountVnd: inv.FinalAmountVnd,
            Message: "OK");

        var signedReturn = BuildSignedCallbackParams(order.Invoice.VnpTxnRef, order.Invoice.FinalAmountVnd, "00", "00");
        var synced = await service.SyncVnPayOrderFromReturnAsync(signedReturn, allowSandboxFallback: true, "127.0.0.1");

        Assert.True(synced.SignatureValid);
        Assert.Equal("Paid", synced.InvoiceStatus);
        Assert.False(synced.SandboxFallbackAvailable);
        Assert.Single(await db.Subscriptions.Where(s => s.InvoiceId == order.Invoice.Id).ToListAsync());
    }

    [Fact]
    public async Task SandboxConfirm_BlockedOutsideDev_AndConfirmsSignedReturnIdempotentlyInDev()
    {
        var dbOptions = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"vnpay_sandbox_{Guid.NewGuid():N}")
            .Options;
        await using var db = new SmartFitnessDbContext(dbOptions);

        var options = new VnPayOptions
        {
            TmnCode = TestTmnCode,
            HashSecret = TestHashSecret,
            BaseUrl = VnPayOptions.DefaultSandboxBaseUrl,
            QueryUrl = VnPayOptions.DefaultSandboxQueryUrl,
            ReturnUrl = VnPayOptions.DefaultReturnUrl,
            IpnUrl = VnPayOptions.DefaultIpnUrl
        };
        var eventLogService = new EventLogService(db);
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);

        var fakeClient = new FakeVnPayQueryClient
        {
            Handler = _ => new VnPayQueryDrResult(false, false, "99", null, null, null, "Unexpected error")
        };
        var service = new OrderPaymentService(db, options, eventLogService, notificationService: null, fakeClient);

        var order = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Pt", PtPackageId: seed.PtPkg.Id, AssignedPtId: seed.Pt.Id, PromotionCode: "GIAM10"),
            "127.0.0.1");
        Assert.Equal(4_500_000m, order.Invoice.FinalAmountVnd);

        var signedReturn = BuildSignedCallbackParams(order.Invoice.VnpTxnRef, order.Invoice.FinalAmountVnd, "00", "00");

        // Sync detects QueryDR failed and exposes SandboxFallbackAvailable in Dev
        var syncDev = await service.SyncVnPayOrderFromReturnAsync(signedReturn, allowSandboxFallback: true, "127.0.0.1");
        Assert.Equal("Pending", syncDev.InvoiceStatus);
        Assert.True(syncDev.SandboxFallbackAvailable);
        Assert.NotNull(syncDev.SyncNote);

        // Production forbids sandbox confirm
        var prodEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.ConfirmSandboxOrderFromSignedReturnAsync(signedReturn, isDevelopment: false, "127.0.0.1"));
        Assert.Equal(403, prodEx.StatusCode);

        // Tampered signature rejected even in Dev
        var tampered = new Dictionary<string, string>(signedReturn, StringComparer.Ordinal)
        {
            ["vnp_Amount"] = "100000"
        };
        await Assert.ThrowsAsync<DomainException>(() =>
            service.ConfirmSandboxOrderFromSignedReturnAsync(tampered, isDevelopment: true, "127.0.0.1"));

        // Valid signed return confirms in Dev & activates once
        var confirmed = await service.ConfirmSandboxOrderFromSignedReturnAsync(signedReturn, isDevelopment: true, "127.0.0.1");
        var confirmedAgain = await service.ConfirmSandboxOrderFromSignedReturnAsync(signedReturn, isDevelopment: true, "127.0.0.1");

        Assert.Equal("Paid", confirmed.InvoiceStatus);
        Assert.Equal("Paid", confirmedAgain.InvoiceStatus);
        Assert.Single(await db.Subscriptions.Where(s => s.InvoiceId == order.Invoice.Id).ToListAsync());
        Assert.Equal(1, (await db.Promotions.SingleAsync(p => p.Id == seed.Promo.Id)).UsedCount);
    }

    [Fact]
    public async Task ListActivePromotions_FiltersInactiveExpiredAndExhaustedPromotions()
    {
        var dbOptions = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"active_promos_{Guid.NewGuid():N}")
            .Options;
        await using var db = new SmartFitnessDbContext(dbOptions);

        var nowUtc = VietnamTime.NowUtc;
        db.Promotions.AddRange(
            new Promotion
            {
                Id = Guid.NewGuid(),
                Code = "ACTIVE_OK",
                Name = "Khả dụng",
                DiscountType = DiscountType.FixedAmount,
                DiscountValue = 50_000m,
                MaxUses = 10,
                UsedCount = 3,
                ValidFrom = nowUtc.AddDays(-2),
                ValidTo = nowUtc.AddDays(5),
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            },
            new Promotion
            {
                Id = Guid.NewGuid(),
                Code = "EXHAUSTED",
                Name = "Hết lượt",
                DiscountType = DiscountType.Percent,
                DiscountValue = 20m,
                MaxUses = 5,
                UsedCount = 5,
                ValidFrom = nowUtc.AddDays(-2),
                ValidTo = nowUtc.AddDays(5),
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            },
            new Promotion
            {
                Id = Guid.NewGuid(),
                Code = "EXPIRED",
                Name = "Hết hạn",
                DiscountType = DiscountType.Percent,
                DiscountValue = 15m,
                MaxUses = null,
                UsedCount = 0,
                ValidFrom = nowUtc.AddDays(-10),
                ValidTo = nowUtc.AddDays(-1),
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            },
            new Promotion
            {
                Id = Guid.NewGuid(),
                Code = "INACTIVE",
                Name = "Tạm tắt",
                DiscountType = DiscountType.Percent,
                DiscountValue = 15m,
                MaxUses = null,
                UsedCount = 0,
                ValidFrom = nowUtc.AddDays(-1),
                ValidTo = nowUtc.AddDays(10),
                IsActive = false,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            });
        await db.SaveChangesAsync();

        var service = new PlanPromotionService(db, new EventLogService(db));
        var active = await service.ListActivePromotionsAsync();

        var item = Assert.Single(active);
        Assert.Equal("ACTIVE_OK", item.Code);
    }

    [Fact]
    public async Task CreatePromotion_DistributesToAllMembersWithNotifications_AndAllowsEachMemberOnceUntilExpiry()
    {
        var dbOptions = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"member_vouchers_{Guid.NewGuid():N}")
            .Options;
        await using var db = new SmartFitnessDbContext(dbOptions);

        var nowUtc = VietnamTime.NowUtc;
        var admin = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin@voucher.local",
            FullName = "Admin",
            PasswordHash = "h",
            Role = UserRole.Admin,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var member1 = new User
        {
            Id = Guid.NewGuid(),
            Email = "m1@voucher.local",
            FullName = "Hội viên 1",
            PasswordHash = "h",
            Role = UserRole.Member,
            IsLocked = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var member2 = new User
        {
            Id = Guid.NewGuid(),
            Email = "m2@voucher.local",
            FullName = "Hội viên 2",
            PasswordHash = "h",
            Role = UserRole.Member,
            IsLocked = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var lockedMember = new User
        {
            Id = Guid.NewGuid(),
            Email = "locked@voucher.local",
            FullName = "Hội viên khóa",
            PasswordHash = "h",
            Role = UserRole.Member,
            IsLocked = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var staff = new User
        {
            Id = Guid.NewGuid(),
            Email = "staff@voucher.local",
            FullName = "Lễ tân",
            PasswordHash = "h",
            Role = UserRole.Staff,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var hvPlan = new MembershipPlan
        {
            Id = Guid.NewGuid(),
            Name = "Gói 1 tháng",
            DurationDays = 30,
            DurationMonths = 1,
            PriceVnd = 1_000_000m,
            IsDiscontinued = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(admin, member1, member2, lockedMember, staff);
        db.MembershipPlans.Add(hvPlan);
        await db.SaveChangesAsync();

        var eventLogService = new EventLogService(db);
        var notificationService = new NotificationService(
            db,
            new NullNotificationRealtimeNotifier(),
            new StubWebPushClient(),
            eventLogService,
            NullLogger<NotificationService>.Instance);

        var planService = new PlanPromotionService(db, eventLogService, notificationService);
        var orderService = new OrderPaymentService(
            db,
            new VnPayOptions
            {
                TmnCode = TestTmnCode,
                HashSecret = TestHashSecret,
                BaseUrl = VnPayOptions.DefaultSandboxBaseUrl,
                QueryUrl = VnPayOptions.DefaultSandboxQueryUrl,
                ReturnUrl = VnPayOptions.DefaultReturnUrl,
                IpnUrl = VnPayOptions.DefaultIpnUrl
            },
            eventLogService);
        var cashService = new CashPaymentService(db, eventLogService);

        var promo = await planService.CreatePromotionAsync(
            new CreatePromotionRequest(
                "TET2027",
                "Vé ưu đãi Tết 2027",
                "FixedAmount",
                100_000m,
                MaxUses: null,
                ValidFrom: nowUtc.AddHours(-1),
                ValidTo: nowUtc.AddDays(15),
                IsActive: true),
            admin.Id,
            "127.0.0.1");

        Assert.Null(promo.MaxUses);
        Assert.Equal(3, promo.IssuedVoucherCount); // 3 Member accounts (excl. Staff)

        // Notifications sent to non-locked members only, with /member/plans deepLink
        var notifs = await db.Notifications.ToListAsync();
        Assert.Equal(2, notifs.Count);
        Assert.All(notifs, n =>
        {
            Assert.Contains("TET2027", n.Title);
            Assert.Equal("/member/plans", n.DeepLink);
        });
        Assert.DoesNotContain(notifs, n => n.UserId == lockedMember.Id || n.UserId == staff.Id);

        // Member 1 uses TET2027 via VNPay
        var m1VouchersBefore = await planService.ListMemberVouchersAsync(member1.Id);
        var m1Voucher = Assert.Single(m1VouchersBefore);
        Assert.Equal("Available", m1Voucher.EffectiveStatus);

        var order1 = await orderService.CreateVnPayOrderAsync(
            member1.Id,
            new CreateOrderRequest("Hv", MembershipPlanId: hvPlan.Id, PromotionCode: "TET2027"),
            "127.0.0.1");
        Assert.Equal(900_000m, order1.Invoice.FinalAmountVnd);

        var ipn1 = await orderService.ProcessVnPayIpnAsync(
            BuildSignedCallbackParams(order1.Invoice.VnpTxnRef, 900_000m));
        Assert.Equal("00", ipn1.RspCode);

        // Used vouchers are no longer returned to member wallet
        var m1VouchersAfter = await planService.ListMemberVouchersAsync(member1.Id);
        Assert.Empty(m1VouchersAfter);

        var m1DbVoucher = await db.MemberVouchers
            .SingleAsync(v => v.PromotionId == promo.Id && v.MemberId == member1.Id);
        Assert.True(m1DbVoucher.IsUsed);
        Assert.Equal(order1.Invoice.Id, m1DbVoucher.InvoiceId);

        // Member 1 cannot preview or reuse TET2027 again
        var reuseEx = await Assert.ThrowsAsync<DomainException>(() =>
            planService.PreviewPromotionAsync(
                new PreviewPromotionRequest("TET2027", MembershipPlanId: hvPlan.Id, MemberId: member1.Id)));
        Assert.Equal("VOUCHER_ALREADY_USED", reuseEx.Code);
        Assert.Equal(409, reuseEx.StatusCode);

        var cashReuseEx = await Assert.ThrowsAsync<DomainException>(() =>
            cashService.RecordCashPaymentAsync(
                staff.Id,
                new CashPaymentRequest(member1.Id, "Hv", MembershipPlanId: hvPlan.Id, PromotionCode: "TET2027")));
        Assert.Equal("VOUCHER_ALREADY_USED", cashReuseEx.Code);

        // Member 2 can still use their own TET2027 voucher via Cash
        var cash2 = await cashService.RecordCashPaymentAsync(
            staff.Id,
            new CashPaymentRequest(member2.Id, "Hv", MembershipPlanId: hvPlan.Id, PromotionCode: "TET2027"));
        Assert.Equal(900_000m, cash2.Invoice.FinalAmountVnd);

        Assert.Empty(await planService.ListMemberVouchersAsync(member2.Id));
        Assert.Equal(2, (await db.Promotions.SingleAsync(p => p.Id == promo.Id)).UsedCount);

        // Brand-new Member registered afterwards also receives active TET2027 voucher automatically
        var authService = new AuthService(
            db,
            new JwtTokenService(new JwtOptions
            {
                Issuer = "Test",
                Audience = "Test",
                SecretKey = new string('x', 48),
                AccessTokenMinutes = 15
            }),
            eventLogService,
            new NoOpEmailSender(),
            new UserLockCache(db, new MemoryCache(new MemoryCacheOptions()), NullLogger<UserLockCache>.Instance, redis: null),
            planService);

        var registered = await authService.RegisterAsync(
            new SmartFitness.Core.DTOs.Auth.RegisterRequest(
                "newmember@voucher.local",
                null,
                "Password@123",
                "Hội viên Mới"),
            "127.0.0.1");

        var newMemberVouchers = await planService.ListMemberVouchersAsync(registered.User.Id);
        var newVoucher = Assert.Single(newMemberVouchers);
        Assert.Equal("TET2027", newVoucher.Code);
        Assert.Equal("Available", newVoucher.EffectiveStatus);
    }

    private static Dictionary<string, string> ParseUrlQueryDictionary(string url)
    {
        var uri = new Uri(url, UriKind.Absolute);
        var nvc = HttpUtility.ParseQueryString(uri.Query);
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string? key in nvc.AllKeys)
        {
            if (!string.IsNullOrEmpty(key))
            {
                dict[key] = nvc[key] ?? string.Empty;
            }
        }
        return dict;
    }

    [Fact]
    public async Task MockPaymentGateway_EndToEnd_HandlesImmediateIpn_DelayedQueryDr_AndCancelledWithoutBurningVoucher()
    {
        var dbOptions = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"mock_gw_{Guid.NewGuid():N}")
            .Options;
        await using var db = new SmartFitnessDbContext(dbOptions);

        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedCatalogAsync(db, nowUtc);
        var options = new VnPayOptions
        {
            Mode = VnPayOptions.ModeMock,
            TmnCode = TestTmnCode,
            HashSecret = TestHashSecret,
            BaseUrl = VnPayOptions.DefaultSandboxBaseUrl,
            QueryUrl = VnPayOptions.DefaultSandboxQueryUrl,
            ReturnUrl = "http://localhost:5173/payment/vnpay-return",
            IpnUrl = VnPayOptions.DefaultIpnUrl
        };
        var eventLogService = new EventLogService(db);
        var mockStore = new InMemoryMockVnPayStore(new MemoryCache(new MemoryCacheOptions()));
        var queryClient = new CompositeVnPayQueryClient(
            null!, // unused when mockStore has entry
            mockStore);

        var service = new OrderPaymentService(
            db,
            options,
            eventLogService,
            notificationService: null,
            queryClient);
        var mockGateway = new MockPaymentGatewayService(
            db,
            options,
            service,
            mockStore,
            eventLogService);
        var planService = new PlanPromotionService(db, eventLogService);

        // Give member a distributed voucher for GIAM10
        db.MemberVouchers.Add(new MemberVoucher
        {
            Id = Guid.NewGuid(),
            PromotionId = seed.Promo.Id,
            MemberId = seed.Member.Id,
            ReceivedAt = nowUtc,
            IsUsed = false
        });
        await db.SaveChangesAsync();

        // 1. Mock gateway blocked outside Dev
        var prodEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.CreateVnPayOrderAsync(
                seed.Member.Id,
                new CreateOrderRequest("Hv", MembershipPlanId: seed.HvPlan.Id, Gateway: "Mock"),
                "127.0.0.1",
                allowMockGateway: false));
        Assert.Equal(403, prodEx.StatusCode);

        // 2. Cancelled payment marks invoice Failed WITHOUT burning voucher
        var cancelledOrder = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Hv", MembershipPlanId: seed.HvPlan.Id, PromotionCode: "GIAM10", Gateway: "Mock"),
            "127.0.0.1",
            allowMockGateway: true,
            requestOrigin: "http://localhost:5173");

        Assert.StartsWith("http://localhost:5173/mock-payment/vnpay?", cancelledOrder.PaymentUrl);
        var cancelledParams = ParseUrlQueryDictionary(cancelledOrder.PaymentUrl);
        var cancelledSession = await mockGateway.GetSessionAsync(cancelledParams);
        Assert.True(cancelledSession.SignatureValid);
        Assert.Equal(900_000m, cancelledSession.FinalAmountVnd);

        var cancelComplete = await mockGateway.CompletePaymentAsync(
            new CompleteMockPaymentRequest(cancelledParams, "Cancelled", "NCB", SendIpnImmediately: true),
            "127.0.0.1");
        Assert.Equal("24", cancelComplete.VnpResponseCode);
        Assert.Equal("00", cancelComplete.IpnRspCode);
        Assert.Equal(InvoiceStatus.Failed, (await db.Invoices.SingleAsync(i => i.Id == cancelledOrder.Invoice.Id)).Status);
        Assert.Single(await planService.ListMemberVouchersAsync(seed.Member.Id)); // voucher NOT consumed

        // 3. Delayed IPN success -> stays Pending at Return URL (BR-11), then Sync resolves via QueryDR mockStore!
        var delayedOrder = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Hv", MembershipPlanId: seed.HvPlan.Id, PromotionCode: "GIAM10", Gateway: "Mock"),
            "127.0.0.1",
            allowMockGateway: true,
            requestOrigin: "http://localhost:5173");

        var delayedParams = ParseUrlQueryDictionary(delayedOrder.PaymentUrl);
        var delayedComplete = await mockGateway.CompletePaymentAsync(
            new CompleteMockPaymentRequest(delayedParams, "Success", "VNPAYQR", SendIpnImmediately: false),
            "127.0.0.1");

        Assert.Equal("00", delayedComplete.VnpResponseCode);
        Assert.False(delayedComplete.IpnDispatched);
        var returnQueryDict = ParseUrlQueryDictionary(delayedComplete.RedirectUrl);

        var returnCheckBeforeSync = await service.ProcessVnPayReturnAsync(returnQueryDict, allowSandboxFallback: true);
        Assert.True(returnCheckBeforeSync.SignatureValid);
        Assert.Equal("Pending", returnCheckBeforeSync.InvoiceStatus); // BR-11 preserved

        var synced = await service.SyncVnPayOrderFromReturnAsync(returnQueryDict, allowSandboxFallback: true, "127.0.0.1");
        Assert.Equal("Paid", synced.InvoiceStatus);
        Assert.Single(await db.Subscriptions.Where(s => s.InvoiceId == delayedOrder.Invoice.Id).ToListAsync());
        Assert.Empty(await planService.ListMemberVouchersAsync(seed.Member.Id)); // voucher now consumed & hidden!

        // 4. Immediate IPN success activates right away
        var immediateOrder = await service.CreateVnPayOrderAsync(
            seed.Member.Id,
            new CreateOrderRequest("Pt", PtPackageId: seed.PtPkg.Id, AssignedPtId: seed.Pt.Id, Gateway: "Mock"),
            "127.0.0.1",
            allowMockGateway: true);
        var immediateParams = ParseUrlQueryDictionary(immediateOrder.PaymentUrl);
        var immediateComplete = await mockGateway.CompletePaymentAsync(
            new CompleteMockPaymentRequest(immediateParams, "Success", "VISA", SendIpnImmediately: true),
            "127.0.0.1");

        Assert.True(immediateComplete.IpnDispatched);
        Assert.Equal("00", immediateComplete.IpnRspCode);
        var paidInv = await db.Invoices.SingleAsync(i => i.Id == immediateOrder.Invoice.Id);
        Assert.Equal(InvoiceStatus.Paid, paidInv.Status);
        Assert.StartsWith("MOCK", paidInv.VnpTransactionNo);
    }
}
