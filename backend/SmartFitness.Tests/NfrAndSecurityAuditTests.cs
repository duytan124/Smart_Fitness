using System.Diagnostics;
using System.Security.Claims;
using System.Text;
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
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;
using Xunit.Abstractions;

namespace SmartFitness.Tests;

/// <summary>
/// Kiểm thử hiệu năng NFR (5.000 hội viên + 15.000 check-in), idempotency của DemoScenarioSeeder,
/// và kiểm toán bảo mật (BR-36 403, VNPay tampered HMAC "97", chặn upload giả mạo/quá dung lượng, event_logs 0 secret/PII).
/// </summary>
public class NfrAndSecurityAuditTests(ITestOutputHelper output)
{
    private const string TestJwtSecret = "nfr-sec-jwt-secret-key-at-least-32-bytes-long!!";
    private const string TestVnPayTmnCode = "SECTMN01";
    private const string TestVnPaySecret = "SEC_VNPAY_HASH_SECRET_KEY_FOR_TESTING_ONLY";
    private const string TestAiEncryptionKey = "sec-audit-ai-keypool-master-secret-32b!";

    private sealed class CapturingEmailSender : IEmailSender
    {
        public List<string> Bodies { get; } = [];
        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
        {
            Bodies.Add(body);
            return Task.CompletedTask;
        }
    }

    private sealed class NoOpFileStorage : IFileStorage
    {
        public Task<string> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct = default) =>
            Task.FromResult(objectKey);
        public Task<string> GetUrlAsync(string objectKey, TimeSpan? expiry = null, CancellationToken ct = default) =>
            Task.FromResult($"https://storage.local/{objectKey}");
        public Task DeleteAsync(string objectKey, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeAiChatClient : IAiChatClient
    {
        public Task<AiChatClientResult> AskAsync(AiChatProxyRequest request, CancellationToken ct = default) =>
            Task.FromResult(new AiChatClientResult(true, 200, new AiChatRawPayload("Phản hồi FAQ", [], false, false), null));
    }

    private static SmartFitnessDbContext CreateDb(string prefix) =>
        new(new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"{prefix}_{Guid.NewGuid():N}")
            .Options);

    [Fact]
    public async Task Nfr_5000Members_15000Checkins_QueriesAndExports_Under3Seconds()
    {
        await using var db = CreateDb("nfr_5k");
        var seedWatch = Stopwatch.StartNew();
        var seeded = await PerfBenchmarkSeeder.SeedAsync(db, memberCount: 5000, days: 30, checkinsPerDay: 500);
        seedWatch.Stop();

        Assert.Equal(5000, seeded.TotalPerfMembers);
        Assert.Equal(15000, seeded.TotalCheckins);
        output.WriteLine($"[NFR] PerfBenchmarkSeeder(5000 HV, 15000 check-in, 5000 invoices): {seedWatch.ElapsedMilliseconds} ms");

        var eventLogs = new EventLogService(db);
        var lockCache = new UserLockCache(db, new MemoryCache(new MemoryCacheOptions()), NullLogger<UserLockCache>.Instance);
        var memberService = new MemberAccountService(db, lockCache, eventLogs, []);
        var dashboardService = new AdminDashboardService(db, eventLogs);
        var adminId = Guid.NewGuid();
        var fromDate = VietnamTime.Today.AddDays(-29);
        var toDate = VietnamTime.Today;

        // 1. MemberAccountService.ListMembersAsync (search + filter + page) < 3000 ms
        var swList = Stopwatch.StartNew();
        var membersPage = await memberService.ListMembersAsync(search: "perf49", isLocked: false, page: 1, pageSize: 20);
        swList.Stop();
        Assert.NotEmpty(membersPage.Items);
        output.WriteLine($"[NFR] ListMembersAsync(search='perf49', page=1, size=20): {swList.ElapsedMilliseconds} ms (matches={membersPage.TotalCount})");
        Assert.True(swList.ElapsedMilliseconds < 3000, $"ListMembersAsync vượt 3000ms: {swList.ElapsedMilliseconds}ms");

        // 2. AdminDashboardService.GetKpiAsync (30-day window) < 3000 ms
        var swKpi = Stopwatch.StartNew();
        var kpi = await dashboardService.GetKpiAsync(fromDate, toDate);
        swKpi.Stop();
        Assert.True(kpi.PaidInvoicesCount >= 5000 || kpi.TotalCheckinsInRange > 0);
        output.WriteLine($"[NFR] GetKpiAsync(30 days): {swKpi.ElapsedMilliseconds} ms (checkins={kpi.TotalCheckinsInRange}, invoices={kpi.PaidInvoicesCount}, revenue={kpi.TotalRevenueVnd})");
        Assert.True(swKpi.ElapsedMilliseconds < 3000, $"GetKpiAsync vượt 3000ms: {swKpi.ElapsedMilliseconds}ms");

        // 3. ExportReportAsync xlsx < 3000 ms
        var swXlsx = Stopwatch.StartNew();
        var xlsx = await dashboardService.ExportReportAsync(fromDate, toDate, "xlsx", adminId, "127.0.0.1");
        swXlsx.Stop();
        Assert.True(xlsx.Content.Length > 0);
        output.WriteLine($"[NFR] ExportReportAsync(xlsx): {swXlsx.ElapsedMilliseconds} ms ({xlsx.Content.Length} bytes)");
        Assert.True(swXlsx.ElapsedMilliseconds < 3000, $"Export xlsx vượt 3000ms: {swXlsx.ElapsedMilliseconds}ms");

        // 4. ExportReportAsync csv < 3000 ms
        var swCsv = Stopwatch.StartNew();
        var csv = await dashboardService.ExportReportAsync(fromDate, toDate, "csv", adminId, "127.0.0.1");
        swCsv.Stop();
        Assert.True(csv.Content.Length > 0);
        output.WriteLine($"[NFR] ExportReportAsync(csv): {swCsv.ElapsedMilliseconds} ms ({csv.Content.Length} bytes)");
        Assert.True(swCsv.ElapsedMilliseconds < 3000, $"Export csv vượt 3000ms: {swCsv.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task Nfr_AiChatbot_GetMessages_Cursor20Over200_Under500Ms()
    {
        await using var db = CreateDb("nfr_chat");
        var nowUtc = VietnamTime.NowUtc;
        var user = new User { Id = Guid.NewGuid(), Email = "chatperf@seed.local", FullName = "Chat Perf", PasswordHash = "hash", Role = UserRole.Member, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        db.Users.Add(user);

        var messages = new List<AiChatMessage>(200);
        for (var i = 1; i <= 200; i++)
        {
            messages.Add(new AiChatMessage
            {
                Id = i,
                UserId = user.Id,
                Sender = i % 2 == 0 ? AiChatSender.Assistant : AiChatSender.User,
                Content = $"Tin nhắn kiểm thử hiệu năng số {i}",
                VisibilityTier = nameof(KnowledgeVisibility.Public),
                CreatedAt = nowUtc.AddMinutes(-200 + i)
            });
        }
        db.AiChatMessages.AddRange(messages);
        await db.SaveChangesAsync();

        var gate = new DatabaseSubscriptionGateService(db);
        var eventLogs = new EventLogService(db);
        var aiOptions = new AiKeyPoolOptions { EncryptionKey = TestAiEncryptionKey, CooldownSeconds = 60, GeminiModel = "gemini-2.5-flash", RoadmapTimeoutSeconds = 20 };
        var keyPool = new AiKeyPoolService(db, aiOptions, eventLogs, NullLogger<AiKeyPoolService>.Instance);
        var chatbot = new AiChatbotService(db, gate, keyPool, new FakeAiChatClient(), aiOptions, new MemoryCache(new MemoryCacheOptions()), eventLogs);

        var sw = Stopwatch.StartNew();
        var page = await chatbot.GetMessagesAsync(user.Id, UserRole.Member, beforeId: 181, limit: 20);
        sw.Stop();

        Assert.Equal(20, page.Items.Count);
        output.WriteLine($"[NFR] AiChatbotService.GetMessagesAsync(beforeId=181, limit=20 over 200): {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.ElapsedMilliseconds < 500, $"GetMessagesAsync vượt 500ms: {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task DemoScenarioSeeder_RunsTwiceIdempotently_WithExactExpectedCounts()
    {
        await using var db = CreateDb("demo_seed_idem");

        var first = await DemoScenarioSeeder.SeedAsync(db);
        var second = await DemoScenarioSeeder.SeedAsync(db);

        Assert.Equal(1, first.AdminCount);
        Assert.Equal(2, first.StaffCount);
        Assert.Equal(3, first.PtCount);
        Assert.Equal(30, first.MemberCount);
        Assert.Equal(14, first.EquipmentCount);
        Assert.Equal(35, first.ExerciseCount);
        Assert.Equal(24, first.FoodCount);
        Assert.Equal(12, first.KnowledgeDocCount);
        Assert.Equal(first, second);

        Assert.Equal(6, await db.KnowledgeDocs.CountAsync(d => d.Visibility == KnowledgeVisibility.Public));
        Assert.Equal(6, await db.KnowledgeDocs.CountAsync(d => d.Visibility == KnowledgeVisibility.Internal));
        Assert.Equal(18, await db.PtWeeklyAvailabilities.CountAsync()); // 3 PT × 6 ngày (T2–T7)
        Assert.Equal(1, await db.Promotions.CountAsync(p => p.Code == "WELCOME10"));
        Assert.Equal(2, await db.FreezeRecords.CountAsync());

        // Kiểm tra không có email ngoài *@seed.local (zero real PII)
        var nonSeedEmails = await db.Users
            .Where(u => u.Email != null && !u.Email.EndsWith("@seed.local"))
            .CountAsync();
        Assert.Equal(0, nonSeedEmails);

        output.WriteLine($"[SEED] DemoScenarioSeeder idempotent: Admin={second.AdminCount}, Staff={second.StaffCount}, PT={second.PtCount}, Member={second.MemberCount}, Eq={second.EquipmentCount}, Ex={second.ExerciseCount}, Food={second.FoodCount}, KB={second.KnowledgeDocCount}");
    }

    [Fact]
    public async Task Security_GatingFilter403_TamperedVnPay97_AndInvalidUploadsRejected()
    {
        await using var db = CreateDb("sec_audit");
        var nowUtc = VietnamTime.NowUtc;
        var admin = new User { Id = Guid.NewGuid(), Email = "admin@sec.local", FullName = "Admin Sec", PasswordHash = "hash", Role = UserRole.Admin, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var pt = new User { Id = Guid.NewGuid(), Email = "pt@sec.local", FullName = "PT Sec", PasswordHash = "hash", Role = UserRole.PT, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var member = new User { Id = Guid.NewGuid(), Email = "hv@sec.local", FullName = "HV Sec", PasswordHash = "hash", Role = UserRole.Member, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var plan = new MembershipPlan { Id = Guid.NewGuid(), Name = "Gói 1T", DurationDays = 30, DurationMonths = 1, PriceVnd = 500_000m, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var ptPkg = new PtPackage { Id = Guid.NewGuid(), Name = "PT 12B", TotalSessions = 12, ValidityDays = 60, PriceVnd = 4_000_000m, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var exercise = new Exercise { Id = Guid.NewGuid(), Code = "EX-SEC", Name = "Bài test", PrimaryMuscle = MuscleGroup.Chest, Difficulty = ExerciseDifficulty.Beginner, SetupGuide = "Guide", IsActive = true, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        db.Users.AddRange(admin, pt, member);
        db.MembershipPlans.Add(plan);
        db.PtPackages.Add(ptPkg);
        db.Exercises.Add(exercise);
        await db.SaveChangesAsync();

        var gate = new DatabaseSubscriptionGateService(db);
        var eventLogs = new EventLogService(db);

        // 1. BR-36 RequireActiveMembershipAttribute trả 403 JSON cho None / Expired / Frozen
        foreach (var status in new[] { SubscriptionRecordStatus.Expired, SubscriptionRecordStatus.Frozen, (SubscriptionRecordStatus?)null })
        {
            var oldSubs = await db.Subscriptions.Where(s => s.MemberId == member.Id).ToListAsync();
            db.Subscriptions.RemoveRange(oldSubs);
            if (status.HasValue)
            {
                db.Subscriptions.Add(new Subscription
                {
                    Id = Guid.NewGuid(),
                    MemberId = member.Id,
                    Kind = SubscriptionKind.Hv,
                    MembershipPlanId = plan.Id,
                    Status = status.Value,
                    StartAt = nowUtc.AddDays(-40),
                    EndAt = status == SubscriptionRecordStatus.Expired ? nowUtc.AddDays(-5) : nowUtc.AddDays(10),
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc
                });
            }
            await db.SaveChangesAsync();

            var sp = new ServiceCollection().AddSingleton<ISubscriptionGateService>(gate).BuildServiceProvider();
            var ctx = new DefaultHttpContext
            {
                RequestServices = sp,
                User = new ClaimsPrincipal(new ClaimsIdentity([
                    new Claim(ClaimTypes.NameIdentifier, member.Id.ToString()),
                    new Claim(ClaimTypes.Role, nameof(UserRole.Member))
                ], "SecTest"))
            };
            var executing = new ActionExecutingContext(
                new ActionContext(ctx, new RouteData(), new ActionDescriptor()),
                [],
                new Dictionary<string, object?>(),
                new object());
            await new RequireActiveMembershipAttribute().OnActionExecutionAsync(executing, () =>
                Task.FromResult(new ActionExecutedContext(executing, [], new object())));
            var res = Assert.IsType<JsonResult>(executing.Result);
            Assert.Equal(403, res.StatusCode);
        }

        // 2. Tampered VNPay IPN -> "97", hóa đơn không đổi
        var orderService = new OrderPaymentService(db, new VnPayOptions
        {
            TmnCode = TestVnPayTmnCode,
            HashSecret = TestVnPaySecret,
            BaseUrl = VnPayOptions.DefaultSandboxBaseUrl,
            QueryUrl = VnPayOptions.DefaultSandboxQueryUrl,
            ReturnUrl = VnPayOptions.DefaultReturnUrl,
            IpnUrl = VnPayOptions.DefaultIpnUrl
        }, eventLogs);
        var order = await orderService.CreateVnPayOrderAsync(member.Id, new Core.DTOs.Billing.CreateOrderRequest("Hv", MembershipPlanId: plan.Id), "127.0.0.1");
        var tampered = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_TmnCode"] = TestVnPayTmnCode,
            ["vnp_Amount"] = VnPayHelper.ToVnPayAmount(order.Invoice.FinalAmountVnd).ToString(),
            ["vnp_ResponseCode"] = "00",
            ["vnp_TransactionStatus"] = "00",
            ["vnp_TxnRef"] = order.Invoice.VnpTxnRef,
            ["vnp_SecureHash"] = "0000000000000000000000000000000000000000000000000000000000000000"
        };
        var ipnRes = await orderService.ProcessVnPayIpnAsync(tampered, "127.0.0.1");
        Assert.Equal("97", ipnRes.RspCode);
        Assert.Equal(InvoiceStatus.Pending, (await db.Invoices.FindAsync(order.Invoice.Id))!.Status);

        // 3. Upload video giả mạo magic bytes (400) & quá 15MB (413)
        var exService = new ExerciseLibraryService(db, new NoOpFileStorage(), eventLogs);
        await using (var spoofed = new MemoryStream(Encoding.UTF8.GetBytes("not-a-real-mp4-executable-payload")))
        {
            var err = await Assert.ThrowsAsync<DomainException>(() =>
                exService.UploadExerciseVideoAsync(admin.Id, exercise.Id, "fake.mp4", spoofed.Length, spoofed));
            Assert.Equal(400, err.StatusCode);
        }
        await using (var oversizeVideo = new MemoryStream([0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p']))
        {
            var err = await Assert.ThrowsAsync<DomainException>(() =>
                exService.UploadExerciseVideoAsync(admin.Id, exercise.Id, "big.mp4", MediaUploadValidator.MaxExerciseVideoBytes + 1, oversizeVideo));
            Assert.Equal(413, err.StatusCode);
        }

        // 4. Upload ảnh chat giả mạo magic bytes (400) & quá 5MB (413)
        var activeHv = new Subscription { Id = Guid.NewGuid(), MemberId = member.Id, Kind = SubscriptionKind.Hv, MembershipPlanId = plan.Id, Status = SubscriptionRecordStatus.Active, StartAt = nowUtc, EndAt = nowUtc.AddDays(30), CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var activePt = new Subscription { Id = Guid.NewGuid(), MemberId = member.Id, Kind = SubscriptionKind.Pt, PtPackageId = ptPkg.Id, Status = SubscriptionRecordStatus.Active, StartAt = nowUtc, EndAt = nowUtc.AddDays(60), TotalSessions = 12, AssignedPtId = pt.Id, SellerPtId = pt.Id, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        db.Subscriptions.AddRange(activeHv, activePt);
        await db.SaveChangesAsync();

        var chatService = new DirectChatService(db, gate, new NullChatRealtimeNotifier(), new NoOpFileStorage(), eventLogs);
        var thread = await chatService.EnsureThreadForSubscriptionAsync(member.Id, UserRole.Member, activePt.Id);
        await using (var spoofedImg = new MemoryStream(Encoding.UTF8.GetBytes("<script>alert(1)</script>")))
        {
            var err = await Assert.ThrowsAsync<DomainException>(() =>
                chatService.UploadImageMessageAsync(member.Id, UserRole.Member, thread.Id, "evil.png", spoofedImg.Length, spoofedImg));
            Assert.Equal(400, err.StatusCode);
        }
        await using (var oversizeImg = new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            var err = await Assert.ThrowsAsync<DomainException>(() =>
                chatService.UploadImageMessageAsync(member.Id, UserRole.Member, thread.Id, "huge.png", MediaUploadValidator.MaxChatImageBytes + 1, oversizeImg));
            Assert.Equal(413, err.StatusCode);
        }
    }

    [Fact]
    public async Task Security_EventLogs_ContainZeroRawSecrets_AfterSensitiveFlows()
    {
        await using var db = CreateDb("sec_eventlogs");
        const string rawPassword = "SuperSecretRawPassword!99";
        const string newPassword = "NewUltraSecretPassword!88";
        const string rawGeminiKey = "AIzaSyTopSecretGeminiKeyNeverLogMe123456";

        var nowUtc = VietnamTime.NowUtc;
        var admin = new User { Id = Guid.NewGuid(), Email = "admin@audit.local", FullName = "Admin Audit", PasswordHash = "hash", Role = UserRole.Admin, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        var staff = new User { Id = Guid.NewGuid(), Email = "staff@audit.local", FullName = "Staff Audit", PasswordHash = "hash", Role = UserRole.Staff, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        db.Users.AddRange(admin, staff);
        await db.SaveChangesAsync();

        var eventLogs = new EventLogService(db);
        var emailSender = new CapturingEmailSender();
        var lockCache = new UserLockCache(db, new MemoryCache(new MemoryCacheOptions()), NullLogger<UserLockCache>.Instance);
        var jwt = new JwtTokenService(new JwtOptions { Issuer = "audit", Audience = "audit", SecretKey = TestJwtSecret });
        var authService = new AuthService(db, jwt, eventLogs, emailSender, lockCache);

        // Register + Login + ForgotPassword + ResetPassword
        var registered = await authService.RegisterAsync(new RegisterRequest("secret.check@seed.local", null, rawPassword, "Kiểm toán Bí mật"), "127.0.0.1");
        var loggedIn = await authService.LoginAsync(new LoginRequest("secret.check@seed.local", rawPassword), "127.0.0.1");
        await authService.ForgotPasswordAsync(new ForgotPasswordRequest("secret.check@seed.local"), "127.0.0.1");

        var otpBody = Assert.Single(emailSender.Bodies);
        var otpCode = System.Text.RegularExpressions.Regex.Match(otpBody, @"\b(\d{6})\b").Groups[1].Value;
        Assert.Equal(6, otpCode.Length);
        await authService.ResetPasswordAsync(new ResetPasswordRequest("secret.check@seed.local", otpCode, newPassword), "127.0.0.1");

        // AddAiKey
        var aiOptions = new AiKeyPoolOptions { EncryptionKey = TestAiEncryptionKey, CooldownSeconds = 60, GeminiModel = "gemini-2.5-flash", RoadmapTimeoutSeconds = 20 };
        var keyPool = new AiKeyPoolService(db, aiOptions, eventLogs, NullLogger<AiKeyPoolService>.Instance);
        await keyPool.AddKeyAsync("gemini", "Audit Key", rawGeminiKey, admin.Id, "127.0.0.1");

        // Check-in
        var plan = new MembershipPlan { Id = Guid.NewGuid(), Name = "Gói 1T", DurationDays = 30, DurationMonths = 1, PriceVnd = 500_000m, CreatedAt = nowUtc, UpdatedAt = nowUtc };
        db.MembershipPlans.Add(plan);
        db.Subscriptions.Add(new Subscription { Id = Guid.NewGuid(), MemberId = registered.User.Id, Kind = SubscriptionKind.Hv, MembershipPlanId = plan.Id, Status = SubscriptionRecordStatus.Active, StartAt = nowUtc, EndAt = nowUtc.AddDays(30), CreatedAt = nowUtc, UpdatedAt = nowUtc });
        await db.SaveChangesAsync();

        var gate = new DatabaseSubscriptionGateService(db);
        var checkinService = new CheckinService(db, gate, new RedisCheckinTokenStore(NullLogger<RedisCheckinTokenStore>.Instance, null), eventLogs, new QrCheckinOptions { SecretKey = TestJwtSecret, TtlSeconds = 60 });
        var qr = await checkinService.GenerateMemberQrAsync(registered.User.Id);
        await checkinService.VerifyQrCheckinAsync(staff.Id, qr.Token, ipAddress: "127.0.0.1");

        // Export
        var dashboard = new AdminDashboardService(db, eventLogs);
        await dashboard.ExportReportAsync(VietnamTime.Today.AddDays(-7), VietnamTime.Today, "csv", admin.Id, "127.0.0.1");

        // Quét TOÀN BỘ dòng event_logs
        var logs = await db.EventLogs.AsNoTracking().ToListAsync();
        Assert.NotEmpty(logs);

        var forbiddenSubstrings = new[]
        {
            rawPassword,
            newPassword,
            rawGeminiKey,
            registered.AccessToken,
            registered.RefreshToken,
            loggedIn.AccessToken,
            loggedIn.RefreshToken
        };

        foreach (var log in logs)
        {
            foreach (var secret in forbiddenSubstrings)
            {
                Assert.DoesNotContain(secret, log.MetadataJson, StringComparison.Ordinal);
            }
            // Không rò OTP thô dưới dạng chuỗi độc lập
            Assert.DoesNotContain($"\"{otpCode}\"", log.MetadataJson, StringComparison.Ordinal);
        }

        output.WriteLine($"[SECURITY] Quét {logs.Count} dòng event_logs: 0 password, 0 OTP, 0 JWT/refresh token, 0 Gemini API key bị rò rỉ.");
    }
}
