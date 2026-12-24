using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.DTOs.Auth;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.DTOs.Booking;
using SmartFitness.Core.DTOs.Chat;
using SmartFitness.Core.DTOs.Equipment;
using SmartFitness.Core.DTOs.Profiles;
using SmartFitness.Core.DTOs.Workout;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.BackgroundJobs;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

/// <summary>
/// Bộ kiểm thử nghiệm thu liên mô-đun end-to-end (UAT X-01 → X-10), gọi trực tiếp các service thật
/// trên EF Core InMemory DB và chỉ giả lập các biên ngoài (HTTP/Gemini/Redis/SignalR/Email/Storage).
/// </summary>
public class CrossModuleUatSuiteTests
{
    private const string TestJwtSecret = "uat-test-jwt-secret-key-at-least-32-bytes-long!";
    private const string TestQrSecret = "uat-test-qr-hmac-secret-key-at-least-32-bytes!";
    private const string TestVnPayTmnCode = "UATTMN01";
    private const string TestVnPaySecret = "UAT_VNPAY_HASH_SECRET_KEY_FOR_TESTING_ONLY";
    private const string TestAiEncryptionKey = "uat-test-ai-keypool-master-secret-32b!!";

    private sealed class CapturingEmailSender : IEmailSender
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = [];

        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
        {
            Sent.Add((to, subject, body));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeFileStorage : IFileStorage
    {
        public Task<string> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct = default) =>
            Task.FromResult(objectKey);

        public Task<string> GetUrlAsync(string objectKey, TimeSpan? expiry = null, CancellationToken ct = default) =>
            Task.FromResult($"https://storage.local/{objectKey}");

        public Task DeleteAsync(string objectKey, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class RecordingChatNotifier : IChatRealtimeNotifier
    {
        public List<(Guid ThreadId, bool IsReadOnly, string? Reason)> ReadOnlyEvents { get; } = [];

        public Task NotifyMessageAsync(Guid threadId, DirectChatMessageDto message, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task NotifyThreadReadOnlyChangedAsync(Guid threadId, bool isReadOnly, string? reason, CancellationToken ct = default)
        {
            ReadOnlyEvents.Add((threadId, isReadOnly, reason));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAiExtractClient : IAiExtractClient
    {
        public Task<IReadOnlyList<AiExtractedWorkoutItemDto>> ExtractAsync(
            string fileName,
            byte[] fileBytes,
            IReadOnlyList<AiExtractCatalogItem> catalog,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AiExtractedWorkoutItemDto>>([]);
    }

    private sealed class FakeAiRoadmapClient(Func<AiRoadmapProxyRequest, AiRoadmapClientResult> handler) : IAiRoadmapClient
    {
        public List<AiRoadmapProxyRequest> Captured { get; } = [];

        public Task<AiRoadmapClientResult> GenerateRoadmapAsync(AiRoadmapProxyRequest request, CancellationToken ct = default)
        {
            Captured.Add(request);
            return Task.FromResult(handler(request));
        }
    }

    private sealed class FakeAiChatClient(Func<AiChatProxyRequest, AiChatClientResult> handler) : IAiChatClient
    {
        public List<AiChatProxyRequest> Captured { get; } = [];

        public Task<AiChatClientResult> AskAsync(AiChatProxyRequest request, CancellationToken ct = default)
        {
            Captured.Add(request);
            return Task.FromResult(handler(request));
        }
    }

    private sealed class FakeWebPushClient : IWebPushClient
    {
        public string? VapidPublicKey => null;
        public Task SendAsync(PushSubscriptionRecord sub, string title, string body, string? deepLink, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private static SmartFitnessDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"uat_cross_module_{Guid.NewGuid():N}")
            .Options);

    private static VnPayOptions CreateVnPayOptions() => new()
    {
        TmnCode = TestVnPayTmnCode,
        HashSecret = TestVnPaySecret,
        BaseUrl = VnPayOptions.DefaultSandboxBaseUrl,
        QueryUrl = VnPayOptions.DefaultSandboxQueryUrl,
        ReturnUrl = VnPayOptions.DefaultReturnUrl,
        IpnUrl = VnPayOptions.DefaultIpnUrl
    };

    private static AiKeyPoolOptions CreateAiKeyPoolOptions() => new()
    {
        EncryptionKey = TestAiEncryptionKey,
        CooldownSeconds = 60,
        GeminiModel = "gemini-2.5-flash",
        RoadmapTimeoutSeconds = 20
    };

    private static DateTimeOffset NextWeekdaySlotUtc(int minDaysAhead, int hourVn = 10)
    {
        var date = VietnamTime.Today.AddDays(minDaysAhead);
        while (date.DayOfWeek == DayOfWeek.Sunday)
        {
            date = date.AddDays(1);
        }

        return new DateTimeOffset(date.Year, date.Month, date.Day, hourVn, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
    }

    private static Dictionary<string, string> BuildSignedVnPayParams(
        string vnpTxnRef,
        decimal amountVnd,
        string responseCode = "00",
        string transactionStatus = "00",
        string transactionNo = "14998877")
    {
        var query = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_TmnCode"] = TestVnPayTmnCode,
            ["vnp_Amount"] = VnPayHelper.ToVnPayAmount(amountVnd).ToString(),
            ["vnp_BankCode"] = "NCB",
            ["vnp_OrderInfo"] = $"Thanh toan UAT {vnpTxnRef}",
            ["vnp_ResponseCode"] = responseCode,
            ["vnp_TransactionStatus"] = transactionStatus,
            ["vnp_TransactionNo"] = transactionNo,
            ["vnp_TxnRef"] = vnpTxnRef
        };

        var signData = VnPayHelper.BuildSignedDataString(query);
        query["vnp_SecureHash"] = VnPayHelper.ComputeHmacSha512(signData, TestVnPaySecret);
        return query;
    }

    private static async Task<(User Admin, User Staff, User Pt1, User Pt2, User Member, Subscription HvSub, Subscription PtSub)>
        SeedBasicActorsAndSubscriptionsAsync(
            SmartFitnessDbContext db,
            int hvDurationMonths = 6,
            int hvDurationDays = 180,
            int ptTotalSessions = 12,
            decimal ptPrice = 4_800_000m)
    {
        var nowUtc = VietnamTime.NowUtc;
        var hash = BCrypt.Net.BCrypt.HashPassword("Pass@123456", workFactor: 4);

        var admin = new User { Id = Guid.NewGuid(), Email = "admin@uat.local", FullName = "Admin UAT", PasswordHash = hash, Role = UserRole.Admin, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var staff = new User { Id = Guid.NewGuid(), Email = "staff@uat.local", FullName = "Staff UAT", PasswordHash = hash, Role = UserRole.Staff, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var pt1 = new User { Id = Guid.NewGuid(), Email = "pt1@uat.local", FullName = "PT Một UAT", PasswordHash = hash, Role = UserRole.PT, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var pt2 = new User { Id = Guid.NewGuid(), Email = "pt2@uat.local", FullName = "PT Hai UAT", PasswordHash = hash, Role = UserRole.PT, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var member = new User { Id = Guid.NewGuid(), Email = "hv@uat.local", FullName = "Hội viên UAT", PasswordHash = hash, Role = UserRole.Member, CreatedAt = nowUtc, UpdatedAt = nowUtc };

        db.Users.AddRange(admin, staff, pt1, pt2, member);
        db.StaffProfiles.Add(new StaffProfile { UserId = staff.Id, EmployeeCode = "UATSTF1", HiredAt = VietnamTime.Today.AddMonths(-3), IsActive = true, CreatedAt = nowUtc, UpdatedAt = nowUtc });
        db.PtProfiles.AddRange(
            new PtProfile { UserId = pt1.Id, Tier = PtTier.Junior, BaseSalaryVnd = 6_000_000m, SessionRateVnd = 200_000m, CommissionPercent = 10m, IsActive = true, CreatedAt = nowUtc, UpdatedAt = nowUtc },
            new PtProfile { UserId = pt2.Id, Tier = PtTier.Senior, BaseSalaryVnd = 8_000_000m, SessionRateVnd = 300_000m, CommissionPercent = 8m, IsActive = true, CreatedAt = nowUtc, UpdatedAt = nowUtc });

        for (var dow = 1; dow <= 6; dow++)
        {
            db.PtWeeklyAvailabilities.Add(new PtWeeklyAvailability { Id = Guid.NewGuid(), PtId = pt1.Id, DayOfWeek = dow, StartTime = new TimeOnly(7, 0), EndTime = new TimeOnly(21, 0), IsActive = true, CreatedAt = nowUtc, UpdatedAt = nowUtc });
            db.PtWeeklyAvailabilities.Add(new PtWeeklyAvailability { Id = Guid.NewGuid(), PtId = pt2.Id, DayOfWeek = dow, StartTime = new TimeOnly(7, 0), EndTime = new TimeOnly(21, 0), IsActive = true, CreatedAt = nowUtc, UpdatedAt = nowUtc });
        }

        var hvPlan = new MembershipPlan { Id = Guid.NewGuid(), Name = "UAT HV Plan", DurationDays = hvDurationDays, DurationMonths = hvDurationMonths, PriceVnd = 2_400_000m, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var ptPkg = new PtPackage { Id = Guid.NewGuid(), Name = "UAT PT Package", TotalSessions = ptTotalSessions, ValidityDays = 90, PriceVnd = ptPrice, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        db.MembershipPlans.Add(hvPlan);
        db.PtPackages.Add(ptPkg);

        var hvInv = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = hvPlan.Id,
            OriginalAmountVnd = hvPlan.PriceVnd,
            FinalAmountVnd = hvPlan.PriceVnd,
            PaymentMethod = PaymentMethod.Cash,
            Status = InvoiceStatus.Paid,
            VnpTxnRef = $"UAT-HV-{Guid.NewGuid():N}"[..20],
            StaffId = staff.Id,
            PaidAt = nowUtc,
            ExpiresAt = nowUtc.AddMinutes(30),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var ptInv = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PlanKind = SubscriptionKind.Pt,
            PtPackageId = ptPkg.Id,
            AssignedPtId = pt1.Id,
            SellerPtId = pt1.Id,
            OriginalAmountVnd = ptPkg.PriceVnd,
            FinalAmountVnd = ptPkg.PriceVnd,
            PaymentMethod = PaymentMethod.Cash,
            Status = InvoiceStatus.Paid,
            VnpTxnRef = $"UAT-PT-{Guid.NewGuid():N}"[..20],
            StaffId = staff.Id,
            PaidAt = nowUtc,
            ExpiresAt = nowUtc.AddMinutes(30),
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Invoices.AddRange(hvInv, ptInv);

        var hvSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Hv,
            MembershipPlanId = hvPlan.Id,
            InvoiceId = hvInv.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc,
            EndAt = nowUtc.AddDays(hvDurationDays),
            DurationMonthsSnapshot = hvDurationMonths,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var ptSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = ptPkg.Id,
            InvoiceId = ptInv.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc,
            EndAt = nowUtc.AddDays(90),
            TotalSessions = ptTotalSessions,
            UsedSessions = 0,
            HeldSessions = 0,
            AssignedPtId = pt1.Id,
            SellerPtId = pt1.Id,
            CommissionRateSnapshot = 10m,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Subscriptions.AddRange(hvSub, ptSub);
        await db.SaveChangesAsync();

        return (admin, staff, pt1, pt2, member, hvSub, ptSub);
    }

    [Fact]
    public async Task X01_AccountLock_CancelsFuturePtBookings_WithoutFreezingSubscription_OrDeductingSessions()
    {
        await using var db = CreateDb();
        var (admin, _, pt1, _, member, hvSub, ptSub) = await SeedBasicActorsAndSubscriptionsAsync(db);

        var eventLogs = new EventLogService(db);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var lockCache = new UserLockCache(db, cache, NullLogger<UserLockCache>.Instance);
        var gate = new DatabaseSubscriptionGateService(db);
        var jwt = new JwtTokenService(new JwtOptions { Issuer = "test", Audience = "test", SecretKey = TestJwtSecret });
        var authService = new AuthService(db, jwt, eventLogs, new CapturingEmailSender(), lockCache);
        var bookingService = new PtBookingService(db, gate, eventLogs);
        var lockHook = new PtBookingMemberLockHook(db, eventLogs);
        var memberAccountService = new MemberAccountService(db, lockCache, eventLogs, [lockHook]);

        var slotStart = NextWeekdaySlotUtc(minDaysAhead: 4, hourVn: 9);
        var booking = await bookingService.CreateBookingAsync(member.Id, new CreateBookingRequest(pt1.Id, slotStart));
        await bookingService.ApproveBookingAsync(pt1.Id, booking.Id);

        var locked = await memberAccountService.LockAsync(member.Id, "Vi phạm nội quy phòng tập", admin.Id, "127.0.0.1");
        Assert.True(locked.IsLocked);

        var reloadedBooking = await db.PtBookings.FindAsync(booking.Id);
        Assert.Equal(PtBookingStatus.Cancelled, reloadedBooking!.Status);
        Assert.False(reloadedBooking.HoldSessionActive);

        var reloadedHv = await db.Subscriptions.FindAsync(hvSub.Id);
        var reloadedPt = await db.Subscriptions.FindAsync(ptSub.Id);
        Assert.Equal(SubscriptionRecordStatus.Active, reloadedHv!.Status); // Không tự bảo lưu gói
        Assert.Equal(0, reloadedPt!.UsedSessions); // Không trừ buổi đã dùng
        Assert.Equal(0, reloadedPt.HeldSessions); // Hoàn buổi đang giữ

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            authService.LoginAsync(new LoginRequest(member.Email!, "Pass@123456"), "127.0.0.1"));
        Assert.Equal(403, ex.StatusCode);
    }

    [Fact]
    public async Task X02_Freeze14Days_BlocksApproved_CancelsPending_ExtendsEndDate_AndSwitchesChatReadOnly()
    {
        await using var db = CreateDb();
        var (admin, staff, pt1, _, member, hvSub, ptSub) = await SeedBasicActorsAndSubscriptionsAsync(db, hvDurationMonths: 6, hvDurationDays: 180);

        var eventLogs = new EventLogService(db);
        var gate = new DatabaseSubscriptionGateService(db);
        var notifier = new RecordingChatNotifier();
        var chatService = new DirectChatService(db, gate, notifier, new FakeFileStorage(), eventLogs);
        var bookingService = new PtBookingService(db, gate, eventLogs);
        var freezeBookingHook = new PtBookingFreezeHook(db, eventLogs);
        var freezeChatHook = new DirectChatFreezeHook(db, notifier);
        var actionService = new SubscriptionActionService(db, eventLogs, [freezeBookingHook, freezeChatHook], []);

        var thread = await chatService.EnsureThreadForSubscriptionAsync(member.Id, UserRole.Member, ptSub.Id);
        await chatService.SendMessageAsync(member.Id, UserRole.Member, thread.Id, "Chào HLV trước khi bảo lưu", null);

        var freezeStart = VietnamTime.Today.AddDays(3);
        var freezeEnd = freezeStart.AddDays(13); // 14 ngày bao gồm cả ngày đầu/cuối
        var slotInFreeze = new DateTimeOffset(freezeStart.Year, freezeStart.Month, freezeStart.Day, 10, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
        if (slotInFreeze.DayOfWeek == DayOfWeek.Sunday)
        {
            slotInFreeze = slotInFreeze.AddDays(1);
        }

        // 1. Có buổi Approved trong khoảng bảo lưu -> chặn 409
        var approvedBooking = await bookingService.CreateBookingAsync(member.Id, new CreateBookingRequest(pt1.Id, slotInFreeze));
        await bookingService.ApproveBookingAsync(pt1.Id, approvedBooking.Id);

        var blockEx = await Assert.ThrowsAsync<DomainException>(() =>
            actionService.FreezeSubscriptionAsync(hvSub.Id, staff.Id, new FreezeSubscriptionRequest(freezeStart, freezeEnd, "Đi công tác")));
        Assert.Equal(409, blockEx.StatusCode);

        // 2. Hủy buổi Approved, tạo buổi Pending trong khoảng bảo lưu -> bảo lưu hủy Pending & khóa chat read-only
        await bookingService.CancelAsync(member.Id, UserRole.Member, approvedBooking.Id, "Dời lịch trước bảo lưu");
        var pendingBooking = await bookingService.CreateBookingAsync(member.Id, new CreateBookingRequest(pt1.Id, slotInFreeze.AddHours(3)));

        var originalEndAt = hvSub.EndAt;
        var freezeResult = await actionService.FreezeSubscriptionAsync(
            hvSub.Id,
            staff.Id,
            new FreezeSubscriptionRequest(freezeStart, freezeEnd, "Đi công tác 14 ngày"));

        Assert.Equal(nameof(SubscriptionRecordStatus.Frozen), freezeResult.Subscription.Status);
        var reloadedPending = await db.PtBookings.FindAsync(pendingBooking.Id);
        Assert.Equal(PtBookingStatus.Cancelled, reloadedPending!.Status);
        Assert.False(reloadedPending.HoldSessionActive);
        Assert.Equal(0, (await db.Subscriptions.FindAsync(ptSub.Id))!.HeldSessions);

        var frozenThread = await db.DirectChatThreads.FindAsync(thread.Id);
        Assert.True(frozenThread!.IsReadOnly);

        var chatBlocked = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(member.Id, UserRole.Member, thread.Id, "Gửi khi đang bảo lưu", null));
        Assert.True(chatBlocked.StatusCode is 400 or 403 or 409);

        // 3. Mở lại gói -> gia hạn ngày kết thúc theo ActualDays & mở lại chat
        var unfreezeResult = await actionService.UnfreezeSubscriptionAsync(hvSub.Id, admin.Id);
        Assert.Equal(nameof(SubscriptionRecordStatus.Active), unfreezeResult.Subscription.Status);
        Assert.Equal(originalEndAt.AddDays(unfreezeResult.FreezeRecord.ActualDays), unfreezeResult.Subscription.EndAt);

        var reopenedMsg = await chatService.SendMessageAsync(member.Id, UserRole.Member, thread.Id, "Quay lại tập sau bảo lưu", null);
        Assert.Equal("Quay lại tập sau bảo lưu", reopenedMsg.Text);
    }

    [Fact]
    public async Task X03_SwitchPt_UpdatesCommissionToNewPt_CreditsNewPtSessions_AndTransitionsOldChatReadOnly()
    {
        await using var db = CreateDb();
        var (admin, staff, pt1, pt2, member, _, _) = await SeedBasicActorsAndSubscriptionsAsync(db);

        var eventLogs = new EventLogService(db);
        var gate = new DatabaseSubscriptionGateService(db);
        var notifier = new RecordingChatNotifier();
        var cashService = new CashPaymentService(db, eventLogs);
        var chatService = new DirectChatService(db, gate, notifier, new FakeFileStorage(), eventLogs);
        var reassignHook = new DirectChatPtReassignmentHook(db, gate, notifier);
        var actionService = new SubscriptionActionService(db, eventLogs, [], [reassignHook]);
        var bookingService = new PtBookingService(db, gate, eventLogs);
        var payrollService = new PayrollService(db, eventLogs);

        var ptPkg = await db.PtPackages.FirstAsync();
        var cashSale = await cashService.RecordCashPaymentAsync(staff.Id, new CashPaymentRequest(
            member.Id,
            "Pt",
            PtPackageId: ptPkg.Id,
            AssignedPtId: pt1.Id));

        var ptSubId = cashSale.Subscription.Id;
        var oldThread = await chatService.EnsureThreadForSubscriptionAsync(member.Id, UserRole.Member, ptSubId);
        await chatService.SendMessageAsync(member.Id, UserRole.Member, oldThread.Id, "Tin nhắn lịch sử với PT1", null);

        var switched = await actionService.SwitchPtAsync(
            ptSubId,
            staff.Id,
            new SwitchPtRequest(pt2.Id, "Đổi sang khung giờ tối của PT2"));

        Assert.Equal(pt2.Id, switched.Subscription.SellerPtId); // Hoa hồng gói PT cập nhật cho PT2 mới
        Assert.Equal(pt2.Id, switched.Subscription.AssignedPtId); // Phụ trách mới là PT2
        Assert.Equal(8m, switched.Subscription.CommissionRateSnapshot); // Áp dụng tỷ lệ 8% của PT2

        var reloadedOldThread = await db.DirectChatThreads.FindAsync(oldThread.Id);
        Assert.True(reloadedOldThread!.IsReadOnly);
        await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(member.Id, UserRole.Member, oldThread.Id, "Không gửi được vào luồng cũ", null));

        var newThread = await db.DirectChatThreads.FirstOrDefaultAsync(t => t.SubscriptionId == ptSubId && t.PtId == pt2.Id);
        Assert.NotNull(newThread);
        Assert.False(newThread!.IsReadOnly);
        await chatService.SendMessageAsync(member.Id, UserRole.Member, newThread.Id, "Chào PT2 mới!", null);

        // PT2 hoàn tất 1 buổi dạy để đối chiếu bảng lương
        var slot = NextWeekdaySlotUtc(minDaysAhead: 2, hourVn: 13);
        var b = await bookingService.CreateBookingAsync(member.Id, new CreateBookingRequest(pt2.Id, slot));
        await bookingService.ApproveBookingAsync(pt2.Id, b.Id);
        var bEntity = await db.PtBookings.FindAsync(b.Id);
        bEntity!.StartAt = VietnamTime.NowUtc.AddHours(-3);
        bEntity.EndAt = VietnamTime.NowUtc.AddHours(-1);
        await db.SaveChangesAsync();
        await bookingService.PtCompleteAsync(pt2.Id, b.Id, "Hoàn tất buổi 1");
        await bookingService.MemberConfirmAsync(member.Id, b.Id);

        var yearMonth = VietnamTime.ToVietnamTime(bEntity.EndAt).ToString("yyyy-MM");
        var payrolls = await payrollService.GenerateMonthlyPayrollAsync(yearMonth, admin.Id);
        var pt1Payroll = payrolls.Single(p => p.PtId == pt1.Id);
        var pt2Payroll = payrolls.Single(p => p.PtId == pt2.Id);
        var expectedSwitchedCommission = Math.Round(
            cashSale.Invoice.FinalAmountVnd * 8m / 100m,
            0,
            MidpointRounding.AwayFromZero);

        // PT1 không còn nhận hoa hồng từ hóa đơn của gói đã đổi sang PT2 (chỉ giữ gói ban đầu không đổi PT).
        Assert.DoesNotContain(
            pt1Payroll.Lines,
            l => l.Kind == nameof(PayrollLineKind.Commission) && l.InvoiceId == cashSale.Invoice.Id);
        Assert.Equal(0m, pt1Payroll.SessionPayVnd);
        // PT2 nhận hoa hồng của gói PT vừa chuyển (8% x FinalAmountVnd) + tiền công buổi dạy.
        Assert.Equal(expectedSwitchedCommission, pt2Payroll.CommissionVnd);
        Assert.Contains(
            pt2Payroll.Lines,
            l => l.Kind == nameof(PayrollLineKind.Commission) &&
                 l.InvoiceId == cashSale.Invoice.Id &&
                 l.AmountVnd == expectedSwitchedCommission);
        Assert.Equal(300_000m, pt2Payroll.SessionPayVnd);
    }

    [Fact]
    public async Task X04_VnPayReturnBeforeIpn_DoesNotActivate_TripleIpnIdempotent_AndCashReconciliationMatches()
    {
        await using var db = CreateDb();
        var (admin, staff, _, _, member, _, _) = await SeedBasicActorsAndSubscriptionsAsync(db);
        var otherMember = new User { Id = Guid.NewGuid(), Email = "hv.cash@uat.local", FullName = "Hội viên Tiền mặt", PasswordHash = "hash", Role = UserRole.Member, CreatedAt = VietnamTime.NowUtc, UpdatedAt = VietnamTime.NowUtc };
        db.Users.Add(otherMember);
        await db.SaveChangesAsync();

        var eventLogs = new EventLogService(db);
        var planService = new PlanPromotionService(db, eventLogs);
        var orderService = new OrderPaymentService(db, CreateVnPayOptions(), eventLogs);
        var cashService = new CashPaymentService(db, eventLogs);

        var plan = await planService.CreateMembershipPlanAsync(
            new CreateMembershipPlanRequest("Gói UAT 1 tháng", "Gói kiểm thử", 30, 1, 1_000_000m),
            admin.Id,
            "127.0.0.1");
        await planService.CreatePromotionAsync(
            new CreatePromotionRequest("UAT10", "Giảm 10%", "Percent", 10m, 50, VietnamTime.NowUtc.AddDays(-1), VietnamTime.NowUtc.AddDays(30)),
            admin.Id,
            "127.0.0.1");

        var existingSubCountBefore = await db.Subscriptions.CountAsync(s => s.MemberId == member.Id && s.Kind == SubscriptionKind.Hv);

        var order = await orderService.CreateVnPayOrderAsync(
            member.Id,
            new CreateOrderRequest("Hv", MembershipPlanId: plan.Id, PromotionCode: "UAT10"),
            "127.0.0.1");
        Assert.Equal(900_000m, order.Invoice.FinalAmountVnd);

        var signedParams = BuildSignedVnPayParams(order.Invoice.VnpTxnRef, order.Invoice.FinalAmountVnd);
        var returnResult = await orderService.ProcessVnPayReturnAsync(signedParams);
        Assert.True(returnResult.SignatureValid);
        Assert.Equal(nameof(InvoiceStatus.Pending), returnResult.InvoiceStatus);
        Assert.Equal(existingSubCountBefore, await db.Subscriptions.CountAsync(s => s.MemberId == member.Id && s.Kind == SubscriptionKind.Hv));

        var ipn1 = await orderService.ProcessVnPayIpnAsync(signedParams, "127.0.0.1");
        var ipn2 = await orderService.ProcessVnPayIpnAsync(signedParams, "127.0.0.1");
        var ipn3 = await orderService.ProcessVnPayIpnAsync(signedParams, "127.0.0.1");

        Assert.Equal("00", ipn1.RspCode);
        Assert.Equal("02", ipn2.RspCode);
        Assert.Equal("02", ipn3.RspCode);
        Assert.Equal(existingSubCountBefore + 1, await db.Subscriptions.CountAsync(s => s.MemberId == member.Id && s.Kind == SubscriptionKind.Hv));
        Assert.Equal(1, (await db.Promotions.FirstAsync(p => p.Code == "UAT10")).UsedCount);

        // Cash payment & reconciliation (excludes VNPay invoice)
        var beforeCashCount = (await cashService.GetDailyReconciliationAsync(VietnamTime.Today, staff.Id)).TotalCount;
        var beforeCashVnd = (await cashService.GetDailyReconciliationAsync(VietnamTime.Today, staff.Id)).TotalCashVnd;

        var cashRes = await cashService.RecordCashPaymentAsync(staff.Id, new CashPaymentRequest(otherMember.Id, "Hv", MembershipPlanId: plan.Id));
        var recon = await cashService.GetDailyReconciliationAsync(VietnamTime.Today, staff.Id);
        Assert.Equal(beforeCashCount + 1, recon.TotalCount);
        Assert.Equal(beforeCashVnd + cashRes.Invoice.FinalAmountVnd, recon.TotalCashVnd);
        Assert.DoesNotContain(recon.Receipts, r => r.InvoiceId == order.Invoice.Id);
    }

    [Fact]
    public async Task X05_MaintenanceMachineAndKneeInjury_FilteredByAiRoadmap_TempSwapInWorkout_AndQrWarns()
    {
        await using var db = CreateDb();
        await CoreCatalogSeeder.SeedAsync(db);
        var (admin, _, pt1, _, member, _, _) = await SeedBasicActorsAndSubscriptionsAsync(db);

        var eventLogs = new EventLogService(db);
        var profileService = new MemberProfileService(db, eventLogs);
        var equipmentService = new EquipmentService(db, eventLogs);
        var exerciseService = new ExerciseLibraryService(db, new FakeFileStorage(), eventLogs);
        var planService = new WorkoutPlanService(db, new FakeAiExtractClient(), eventLogs, new AiServiceOptions());
        var sessionService = new WorkoutSessionService(db, eventLogs);

        var aiOptions = CreateAiKeyPoolOptions();
        var keyPool = new AiKeyPoolService(db, aiOptions, eventLogs, NullLogger<AiKeyPoolService>.Instance);
        await keyPool.AddKeyAsync("gemini", "UAT Key", "AIzaSyUatFakeKeyForCrossModuleTest12345", admin.Id);

        var squat = await db.Exercises.FirstAsync(e => e.Code == "EX-BB-SQUAT");
        var legPressMachine = await db.GymEquipments.FirstAsync(e => e.Code == "EQ-LEGPRESS-01");
        var legPressExercise = await db.Exercises.FirstAsync(e => e.Code == "EX-LEG-PRESS");
        var rdl = await db.Exercises.FirstAsync(e => e.Code == "EX-RDL-DB");

        await profileService.UpdateProfileAsync(
            member.Id,
            new UpdateMemberProfileRequest(VietnamTime.Today.AddYears(-25), "Male", 175m, 72m, "Moderate", "GainMuscle"),
            member.Id,
            "Member",
            "127.0.0.1");
        await profileService.AddInjuryAsync(
            member.Id,
            new AddInjuryRequest(InjuryCatalog.KneeInjury, "Moderate", "Đau khớp gối khi Squat"),
            member.Id,
            "Member",
            "127.0.0.1");

        // Chuyển máy Leg Press sang Bảo trì
        await equipmentService.RecordMaintenanceAsync(
            admin.Id,
            legPressMachine.Id,
            new RecordMaintenanceRequest(nameof(GymEquipmentStatus.Maintenance), "Bảo trì cáp định kỳ"));

        var fakeRoadmap = new FakeAiRoadmapClient(req =>
        {
            // Giả lập LLM trả về cả 1 bài cấm (squat) và 1 bài hợp lệ (rdl)
            return new AiRoadmapClientResult(
                Success: true,
                StatusCode: 200,
                Payload: new AiRoadmapRawPayload(
                    "Lộ trình an toàn cho khớp gối",
                    [new AiRoadmapRawWorkoutDay(1, "Chân - Lưng", [
                        new AiRoadmapRawExerciseItem(squat.Id.ToString(), 3, "10", 90, "Không nên xuất hiện"),
                        new AiRoadmapRawExerciseItem(rdl.Id.ToString(), 3, "12", 90, "An toàn hơn")
                    ])],
                    []),
                Error: null);
        });
        var roadmapService = new AiRoadmapService(db, keyPool, fakeRoadmap, aiOptions, eventLogs);
        var roadmap = await roadmapService.GenerateRoadmapAsync(member.Id, 3);

        var captured = Assert.Single(fakeRoadmap.Captured);
        Assert.DoesNotContain(captured.SafeExercises, e => e.Id == squat.Id.ToString());
        Assert.DoesNotContain(captured.SafeExercises, e => e.Id == legPressExercise.Id.ToString());
        Assert.Equal(1, roadmap.DroppedUnsafeExerciseCount);

        // PT tạo giáo án có bài squat -> hội viên tìm thay thế an toàn -> đổi tạm trong session không phá giáo án gốc
        var plan = await planService.CreatePlanAsync(
            pt1.Id,
            isAdmin: false,
            new CreateWorkoutPlanRequest(
                member.Id,
                "Giáo án Chân",
                "Kiểm thử đổi bài tạm",
                nameof(WorkoutPlanSource.PtManual),
                Publish: true,
                ReviewedByPt: true,
                [new WorkoutPlanItemInput(1, 1, squat.Id, squat.Name, 3, "10", 90, null)]));

        var alts = await sessionService.GetSafeAlternativesAsync(squat.Id, member.Id);
        Assert.True(alts.OriginalPlanUnchanged);
        Assert.DoesNotContain(alts.Alternatives, a => a.Id == legPressExercise.Id);
        Assert.Contains(alts.Alternatives, a => a.Id == rdl.Id);

        var session = await sessionService.StartSessionAsync(member.Id, new StartWorkoutSessionRequest(plan.Id, null, null));
        await sessionService.SyncSetsBatchAsync(member.Id, session.Id, new SyncWorkoutSetsRequest(
            [new WorkoutSetSyncItem(Guid.NewGuid(), rdl.Id, squat.Id, 1, 12, 20m, 7m, "Đổi tạm do đau gối", VietnamTime.NowUtc, false)]));

        var reloadedPlanItem = await db.WorkoutPlanItems.FirstAsync(i => i.PlanId == plan.Id);
        Assert.Equal(squat.Id, reloadedPlanItem.ExerciseId); // Giáo án gốc giữ nguyên

        // Quét QR máy đang bảo trì -> có cảnh báo bảo trì & cảnh báo chấn thương
        var qrResult = await exerciseService.GetExercisesByEquipmentCodeAsync("EQ-LEGPRESS-01", member.Id);
        Assert.True(qrResult.EquipmentUnavailable);
        Assert.False(string.IsNullOrWhiteSpace(qrResult.WarningMessage));
        Assert.Contains(qrResult.Exercises, e => e.HasInjuryWarning);
    }

    [Fact]
    public async Task X06_PtBookingLifecycle_EarlyCancel_LateCancel_MemberNoShowDispute_PtNoShow_AndAutoComplete24h()
    {
        await using var db = CreateDb();
        var (admin, _, pt1, _, member, _, ptSub) = await SeedBasicActorsAndSubscriptionsAsync(db, ptTotalSessions: 12);

        var eventLogs = new EventLogService(db);
        var gate = new DatabaseSubscriptionGateService(db);
        var violationService = new PtViolationService(db, eventLogs);
        var bookingService = new PtBookingService(db, gate, eventLogs, [violationService]);
        var bookingJobs = new BookingBackgroundJobs(db, eventLogs);

        // 1. Hủy sớm >= 3h -> hoàn HeldSessions, UsedSessions không đổi
        var b1 = await bookingService.CreateBookingAsync(member.Id, new CreateBookingRequest(pt1.Id, NextWeekdaySlotUtc(4, 9)));
        await bookingService.ApproveBookingAsync(pt1.Id, b1.Id);
        var c1 = await bookingService.CancelAsync(member.Id, UserRole.Member, b1.Id, "Bận việc báo sớm");
        Assert.Equal(nameof(PtBookingStatus.Cancelled), c1.Status);
        Assert.Equal(0, (await db.Subscriptions.FindAsync(ptSub.Id))!.UsedSessions);

        // 2. Hủy muộn < 3h -> LateCancelled, UsedSessions += 1
        var b2 = await bookingService.CreateBookingAsync(member.Id, new CreateBookingRequest(pt1.Id, NextWeekdaySlotUtc(5, 9)));
        await bookingService.ApproveBookingAsync(pt1.Id, b2.Id);
        var b2Entity = await db.PtBookings.FindAsync(b2.Id);
        b2Entity!.StartAt = VietnamTime.NowUtc.AddMinutes(90);
        b2Entity.EndAt = b2Entity.StartAt.AddMinutes(120);
        await db.SaveChangesAsync();

        var c2 = await bookingService.CancelAsync(member.Id, UserRole.Member, b2.Id, "Hủy sát giờ");
        Assert.Equal(nameof(PtBookingStatus.LateCancelled), c2.Status);
        Assert.Equal(1, (await db.Subscriptions.FindAsync(ptSub.Id))!.UsedSessions);

        // 3. MemberNoShow -> tranh chấp -> Admin hoàn buổi
        var b3 = await bookingService.CreateBookingAsync(member.Id, new CreateBookingRequest(pt1.Id, NextWeekdaySlotUtc(6, 9)));
        await bookingService.ApproveBookingAsync(pt1.Id, b3.Id);
        var b3Entity = await db.PtBookings.FindAsync(b3.Id);
        b3Entity!.StartAt = VietnamTime.NowUtc.AddHours(-3);
        b3Entity.EndAt = VietnamTime.NowUtc.AddHours(-1);
        await db.SaveChangesAsync();

        await bookingService.ReportMemberNoShowAsync(pt1.Id, b3.Id, "Hội viên không đến");
        var disputed = await bookingService.DisputeAsync(member.Id, b3.Id, "Tôi đã đến sảnh tập đúng giờ");
        Assert.Equal(nameof(PtBookingStatus.DisputedPendingResolution), disputed.Status);

        var resolvedMember = await bookingService.AdminResolveAsync(
            admin.Id,
            b3.Id,
            new AdminResolveBookingRequest(PtBookingService.OutcomeRefundMember, false, "Xác minh camera hoàn buổi"));
        Assert.Equal(nameof(PtBookingStatus.Cancelled), resolvedMember.Status);
        Assert.Equal(1, (await db.Subscriptions.FindAsync(ptSub.Id))!.UsedSessions);

        // 4. PtNoShow -> Admin xử lý ghi sổ vi phạm
        var b4 = await bookingService.CreateBookingAsync(member.Id, new CreateBookingRequest(pt1.Id, NextWeekdaySlotUtc(7, 9)));
        await bookingService.ApproveBookingAsync(pt1.Id, b4.Id);
        var b4Entity = await db.PtBookings.FindAsync(b4.Id);
        b4Entity!.StartAt = VietnamTime.NowUtc.AddHours(-3);
        b4Entity.EndAt = VietnamTime.NowUtc.AddHours(-1);
        await db.SaveChangesAsync();

        var ptNoShow = await bookingService.ReportPtNoShowAsync(member.Id, b4.Id, "PT không có mặt");
        Assert.Equal(nameof(PtBookingStatus.PtNoShowPendingResolution), ptNoShow.Status);

        await bookingService.AdminResolveAsync(
            admin.Id,
            b4.Id,
            new AdminResolveBookingRequest(PtBookingService.OutcomeRefundMember, true, "Xác nhận PT vắng không phép"));
        Assert.True(await db.PtViolationLedger.AnyAsync(v => v.PtId == pt1.Id && v.ViolationType == PtViolationType.PtNoShow));

        // 5. Auto-complete 24h job
        var b5 = await bookingService.CreateBookingAsync(member.Id, new CreateBookingRequest(pt1.Id, NextWeekdaySlotUtc(8, 9)));
        await bookingService.ApproveBookingAsync(pt1.Id, b5.Id);
        var b5Entity = await db.PtBookings.FindAsync(b5.Id);
        b5Entity!.StartAt = VietnamTime.NowUtc.AddHours(-3);
        b5Entity.EndAt = VietnamTime.NowUtc.AddHours(-1);
        await db.SaveChangesAsync();
        await bookingService.PtCompleteAsync(pt1.Id, b5.Id, "Hoàn thành chờ HV xác nhận");
        b5Entity.MemberConfirmDeadlineAt = VietnamTime.NowUtc.AddMinutes(-15);
        await db.SaveChangesAsync();

        var autoCompleted = await bookingJobs.AutoCompleteBookings24hAsync();
        Assert.Equal(1, autoCompleted);
        Assert.Equal(PtBookingStatus.Completed, (await db.PtBookings.FindAsync(b5.Id))!.Status);
        Assert.Equal(2, (await db.Subscriptions.FindAsync(ptSub.Id))!.UsedSessions);
    }

    [Fact]
    public async Task X07_Under18Member_SuppressesReeTdeeAndAiMacros_NewInjurySetsFlagWithoutDeletingPlan()
    {
        await using var db = CreateDb();
        await CoreCatalogSeeder.SeedAsync(db);
        var (admin, _, pt1, _, member, _, _) = await SeedBasicActorsAndSubscriptionsAsync(db);

        var eventLogs = new EventLogService(db);
        var profileService = new MemberProfileService(db, eventLogs);
        var nutritionService = new NutritionService(db, eventLogs);
        var planService = new WorkoutPlanService(db, new FakeAiExtractClient(), eventLogs, new AiServiceOptions());
        var aiOptions = CreateAiKeyPoolOptions();
        var keyPool = new AiKeyPoolService(db, aiOptions, eventLogs, NullLogger<AiKeyPoolService>.Instance);
        await keyPool.AddKeyAsync("gemini", "UAT U18", "AIzaSyUnder18TestKeyValueForUnitTest987", admin.Id);

        var dobUnder18 = VietnamTime.Today.AddYears(-16);
        await profileService.UpdateProfileAsync(
            member.Id,
            new UpdateMemberProfileRequest(dobUnder18, "Female", 162m, 52m, "Moderate", "Maintain"),
            member.Id,
            "Member",
            "127.0.0.1");

        var measurement = await profileService.AddBodyMeasurementAsync(
            member.Id,
            new AddBodyMeasurementRequest(162m, 52m, null),
            member.Id,
            "Member",
            "127.0.0.1");
        Assert.True(measurement.IsUnder18);
        Assert.Null(measurement.ReeKcal);
        Assert.Null(measurement.TdeeKcal);

        var target = await nutritionService.GetOrCreateDailyTargetAsync(member.Id, VietnamTime.Today, null, "127.0.0.1");
        Assert.True(target.IsUnder18);
        Assert.Null(target.TargetKcal);
        Assert.Null(target.ProteinG);
        Assert.Null(target.CarbG);
        Assert.Null(target.FatG);

        var roadmapService = new AiRoadmapService(
            db,
            keyPool,
            new FakeAiRoadmapClient(_ => new AiRoadmapClientResult(
                true,
                200,
                new AiRoadmapRawPayload("Lộ trình an toàn tuổi dưới 18", [], []),
                null)),
            aiOptions,
            eventLogs);
        var roadmap = await roadmapService.GenerateRoadmapAsync(member.Id, 3);
        Assert.True(roadmap.IsUnder18);
        Assert.Null(roadmap.Payload.TargetKcal);
        Assert.Null(roadmap.Payload.ProteinG);
        Assert.Null(roadmap.Payload.CarbG);
        Assert.Null(roadmap.Payload.FatG);

        var pushup = await db.Exercises.FirstAsync(e => e.Code == "EX-PUSHUP");
        var plan = await planService.CreatePlanAsync(
            pt1.Id,
            false,
            new CreateWorkoutPlanRequest(
                member.Id,
                "Giáo án U18",
                "Không bị xóa khi thêm chấn thương",
                nameof(WorkoutPlanSource.PtManual),
                Publish: true,
                ReviewedByPt: true,
                [new WorkoutPlanItemInput(1, 1, pushup.Id, pushup.Name, 3, "10", 60, null)]));

        await profileService.AddInjuryAsync(
            member.Id,
            new AddInjuryRequest(InjuryCatalog.ShoulderImpingement, "Mild", "Mỏi vai"),
            member.Id,
            "Member",
            "127.0.0.1");

        var profile = await db.MemberProfiles.FindAsync(member.Id);
        Assert.True(profile!.HasActiveInjuryAlert);
        Assert.NotNull(await db.WorkoutPlans.FindAsync(plan.Id));
        Assert.Equal(1, await db.WorkoutPlanItems.CountAsync(i => i.PlanId == plan.Id));
    }

    [Fact]
    public async Task X08_OfflineWorkoutSync_ThreeSets_DuplicateSkipped_AndConflictNeverSilentlyOverwrites()
    {
        await using var db = CreateDb();
        await CoreCatalogSeeder.SeedAsync(db);
        var (_, _, _, _, member, _, _) = await SeedBasicActorsAndSubscriptionsAsync(db);
        var bench = await db.Exercises.FirstAsync(e => e.Code == "EX-BB-BENCH");

        var sessionService = new WorkoutSessionService(db, new EventLogService(db));
        var session = await sessionService.StartSessionAsync(member.Id, new StartWorkoutSessionRequest(null, null, "Tập offline"));

        var u1 = Guid.NewGuid();
        var u2 = Guid.NewGuid();
        var u3 = Guid.NewGuid();
        var t0 = VietnamTime.NowUtc;

        var initialSets = new[]
        {
            new WorkoutSetSyncItem(u1, bench.Id, null, 1, 10, 60m, 7m, "Hiệp 1", t0, false),
            new WorkoutSetSyncItem(u2, bench.Id, null, 2, 10, 60m, 8m, "Hiệp 2", t0.AddMinutes(2), false),
            new WorkoutSetSyncItem(u3, bench.Id, null, 3, 8, 65m, 9m, "Hiệp 3", t0.AddMinutes(4), false)
        };

        var r1 = await sessionService.SyncSetsBatchAsync(member.Id, session.Id, new SyncWorkoutSetsRequest(initialSets));
        Assert.Equal(3, r1.CreatedCount);

        var r2 = await sessionService.SyncSetsBatchAsync(member.Id, session.Id, new SyncWorkoutSetsRequest(initialSets));
        Assert.Equal(0, r2.CreatedCount);
        Assert.Equal(3, r2.DuplicateSkippedCount);

        // Xung đột không ghi đè ngầm
        var conflicting = new WorkoutSetSyncItem(u1, bench.Id, null, 1, 12, 80m, 9.5m, "Sửa offline", t0.AddMinutes(10), ForceOverwrite: false);
        var r3 = await sessionService.SyncSetsBatchAsync(member.Id, session.Id, new SyncWorkoutSetsRequest([conflicting]));
        Assert.Equal(1, r3.ConflictCount);
        Assert.Equal(60m, (await db.WorkoutSets.FirstAsync(s => s.ClientUuid == u1)).WeightKg);

        // Xác nhận ghi đè tường minh -> cập nhật
        var forced = conflicting with { ForceOverwrite = true };
        var r4 = await sessionService.SyncSetsBatchAsync(member.Id, session.Id, new SyncWorkoutSetsRequest([forced]));
        Assert.Equal(1, r4.UpdatedCount);
        Assert.Equal(80m, (await db.WorkoutSets.FirstAsync(s => s.ClientUuid == u1)).WeightKg);
    }

    [Fact]
    public async Task X09_ExpiredMember_ChatbotPublicOnly_GatingFilter403_CanStillViewHistoryAndRenew()
    {
        await using var db = CreateDb();
        await KnowledgeCatalogSeeder.SeedAsync(db);

        var nowUtc = VietnamTime.NowUtc;
        var member = new User { Id = Guid.NewGuid(), Email = "expired@uat.local", FullName = "Hội viên Hết hạn", PasswordHash = "hash", Role = UserRole.Member, CreatedAt = nowUtc.AddDays(-60), UpdatedAt = nowUtc };
        var plan = new MembershipPlan { Id = Guid.NewGuid(), Name = "Gói 1 tháng", DurationDays = 30, DurationMonths = 1, PriceVnd = 500_000m, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var expiredSub = new Subscription { Id = Guid.NewGuid(), MemberId = member.Id, Kind = SubscriptionKind.Hv, MembershipPlanId = plan.Id, Status = SubscriptionRecordStatus.Expired, StartAt = nowUtc.AddDays(-40), EndAt = nowUtc.AddDays(-10), DurationMonthsSnapshot = 1, CreatedAt = nowUtc.AddDays(-40), UpdatedAt = nowUtc.AddDays(-10) };
        db.Users.Add(member);
        db.MembershipPlans.Add(plan);
        db.Subscriptions.Add(expiredSub);
        db.CheckinLogs.Add(new CheckinLog { Id = Guid.NewGuid(), MemberId = member.Id, Method = CheckinMethod.Qr, Status = CheckinStatus.Success, IsFirstCheckinToday = true, VietnamDate = VietnamTime.Today.AddDays(-15), CheckedInAt = nowUtc.AddDays(-15) });
        await db.SaveChangesAsync();

        var gate = new DatabaseSubscriptionGateService(db);
        var eventLogs = new EventLogService(db);
        var aiOptions = CreateAiKeyPoolOptions();
        var keyPool = new AiKeyPoolService(db, aiOptions, eventLogs, NullLogger<AiKeyPoolService>.Instance);
        var fakeChatClient = new FakeAiChatClient(_ => new AiChatClientResult(true, 200, new AiChatRawPayload("Phản hồi công khai", ["Giờ mở cửa phòng tập"], false, false), null));
        var chatbot = new AiChatbotService(db, gate, keyPool, fakeChatClient, aiOptions, new MemoryCache(new MemoryCacheOptions()), eventLogs);

        var internalCodes = await db.KnowledgeDocs
            .Where(d => d.Visibility == KnowledgeVisibility.Internal)
            .Select(d => d.Code)
            .ToListAsync();

        await chatbot.SendMessageAsync(member.Id, UserRole.Member, "Quy định đặt lịch PT cố định 120 phút và hủy mốc 3 giờ?");
        foreach (var req in fakeChatClient.Captured)
        {
            Assert.DoesNotContain(req.AllowedDocs, d => internalCodes.Contains(d.Code));
        }

        // BR-36 filter chặn 403
        var services = new ServiceCollection().AddSingleton<ISubscriptionGateService>(gate).BuildServiceProvider();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, member.Id.ToString()),
                new Claim(ClaimTypes.Role, nameof(UserRole.Member))
            ], "Test"))
        };
        var actionContext = new ActionExecutingContext(
            new ActionContext(httpContext, new RouteData(), new ActionDescriptor()),
            [],
            new Dictionary<string, object?>(),
            new object());
        await new RequireActiveMembershipAttribute().OnActionExecutionAsync(actionContext, () =>
            Task.FromResult(new ActionExecutedContext(actionContext, [], new object())));
        var jsonResult = Assert.IsType<JsonResult>(actionContext.Result);
        Assert.Equal(403, jsonResult.StatusCode);

        // Vẫn xem được lịch sử check-in & tạo đơn gia hạn
        var checkinService = new CheckinService(db, gate, new RedisCheckinTokenStore(NullLogger<RedisCheckinTokenStore>.Instance, null), eventLogs, new QrCheckinOptions { SecretKey = TestQrSecret, TtlSeconds = 60 });
        var history = await checkinService.ListMemberCheckinsAsync(member.Id);
        Assert.Equal(1, history.TotalCount);

        var orderService = new OrderPaymentService(db, CreateVnPayOptions(), eventLogs);
        var renewal = await orderService.CreateVnPayOrderAsync(member.Id, new CreateOrderRequest("Hv", MembershipPlanId: plan.Id), "127.0.0.1");
        Assert.Equal(nameof(InvoiceStatus.Pending), renewal.Invoice.Status);
    }

    [Fact]
    public async Task X10_ActiveMemberInactive8Days_ChurnRuleMax3Reasons_AdminApproveOnce_SecondWithin7Days429()
    {
        await using var db = CreateDb();
        var (admin, _, _, _, member, _, _) = await SeedBasicActorsAndSubscriptionsAsync(db);

        // Lần check-in gần nhất cách đây 9 ngày (>= 8 ngày)
        var lastDate = VietnamTime.Today.AddDays(-9);
        db.CheckinLogs.Add(new CheckinLog
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Method = CheckinMethod.Qr,
            Status = CheckinStatus.Success,
            IsFirstCheckinToday = true,
            VietnamDate = lastDate,
            CheckedInAt = VietnamTime.NowUtc.AddDays(-9)
        });
        await db.SaveChangesAsync();

        var clock = new MutableTimeProvider(VietnamTime.NowUtc);
        var eventLogs = new EventLogService(db);
        var notifService = new NotificationService(db, new NullNotificationRealtimeNotifier(), new FakeWebPushClient(), eventLogs, NullLogger<NotificationService>.Instance, clock);
        var churnService = new ChurnService(db, notifService, eventLogs, clock);

        var run = await churnService.RunDailyRuleAssessmentAsync(VietnamTime.Today);
        Assert.True(run.EvaluatedMembersCount >= 1);

        var list = await churnService.ListRisksAsync(VietnamTime.Today);
        var risk = Assert.Single(list.Items);
        Assert.Equal(nameof(ChurnAssessmentMode.RuleBased), risk.Mode);
        Assert.True(risk.DaysSinceLastActivity >= 8);
        Assert.InRange(risk.TopReasons.Count, 1, 3);

        var approved = await churnService.ApproveAndNotifyRetentionAsync(risk.Id, admin.Id, "Phòng tập tặng bạn 1 buổi tư vấn lại lộ trình!");
        Assert.True(approved.NotificationId > 0);
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.UserId == member.Id));
        Assert.Equal(1, await db.RetentionDispatchLogs.CountAsync(r => r.MemberId == member.Id));

        var cooldownEx = await Assert.ThrowsAsync<DomainException>(() =>
            churnService.ApproveAndNotifyRetentionAsync(risk.Id, admin.Id, "Nhắc lại lần 2 trong 7 ngày"));
        Assert.Equal(429, cooldownEx.StatusCode);
    }
}
