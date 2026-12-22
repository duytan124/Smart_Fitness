using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class DashboardAndChurnTests
{
    private sealed class FakeTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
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

    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"m8_dashboard_churn_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static User CreateUser(
        UserRole role,
        DateTimeOffset nowUtc,
        string fullName,
        string? email = null,
        string? phone = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Email = email ?? $"{role.ToString().ToLowerInvariant()}_{Guid.NewGuid():N}@test.local",
            Phone = phone,
            FullName = fullName,
            PasswordHash = "hash",
            Role = role,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

    private static Subscription CreateHvSub(
        Guid memberId,
        DateTimeOffset startAt,
        DateTimeOffset endAt,
        SubscriptionRecordStatus status = SubscriptionRecordStatus.Active) =>
        new()
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            Kind = SubscriptionKind.Hv,
            Status = status,
            StartAt = startAt,
            EndAt = endAt,
            CreatedAt = startAt,
            UpdatedAt = startAt
        };

    private static Invoice CreateInvoice(
        Guid memberId,
        SubscriptionKind kind,
        PaymentMethod method,
        InvoiceStatus status,
        decimal amountVnd,
        DateTimeOffset? paidAtUtc,
        DateTimeOffset createdAtUtc) =>
        new()
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            PlanKind = kind,
            OriginalAmountVnd = amountVnd,
            DiscountAmountVnd = 0m,
            FinalAmountVnd = amountVnd,
            PaymentMethod = method,
            Status = status,
            VnpTxnRef = $"TXN{Guid.NewGuid():N}"[..16],
            PaidAt = paidAtUtc,
            ExpiresAt = createdAtUtc.AddMinutes(15),
            CreatedAt = createdAtUtc,
            UpdatedAt = paidAtUtc ?? createdAtUtc
        };

    private static (AdminDashboardService Dashboard, ChurnService Churn, EventLogService Events)
        CreateServices(SmartFitnessDbContext db, FakeTimeProvider clock)
    {
        var eventLogService = new EventLogService(db);
        var notificationService = new NotificationService(
            db,
            new NullNotificationRealtimeNotifier(),
            new StubWebPushClient(),
            eventLogService,
            NullLogger<NotificationService>.Instance,
            clock);
        var churn = new ChurnService(db, notificationService, eventLogService, clock);
        var dashboard = new AdminDashboardService(db, eventLogService, clock);
        return (dashboard, churn, eventLogService);
    }

    [Fact]
    public async Task GetKpiAsync_CountsStrictlyPaidInvoices_SplitsPaymentMethods_AndComputesVietnamPeakHoursAndRenewal()
    {
        // 2026-12-15 03:00Z = 2026-12-15 10:00+07
        var baseUtc = new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(baseUtc);
        await using var db = CreateDbContext();

        var m1 = CreateUser(UserRole.Member, baseUtc, "Nguyễn Văn Một");
        var m2 = CreateUser(UserRole.Member, baseUtc, "Trần Thị Hai");
        db.Users.AddRange(m1, m2);

        // m1 có 2 hóa đơn HV Paid (1 tháng trước + 1 trong kỳ) => được tính là gia hạn.
        // 2026-12-10 18:00Z = 2026-12-11 01:00+07 (thuộc ngày 11/12 giờ VN).
        var dec11Vn = new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);
        var dec12Vn = new DateTimeOffset(2026, 12, 12, 2, 0, 0, TimeSpan.Zero); // 09:00+07

        db.Invoices.AddRange(
            CreateInvoice(m1.Id, SubscriptionKind.Hv, PaymentMethod.VnPay, InvoiceStatus.Paid, 500_000m,
                new DateTimeOffset(2026, 11, 5, 3, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 11, 5, 3, 0, 0, TimeSpan.Zero)),
            CreateInvoice(m1.Id, SubscriptionKind.Hv, PaymentMethod.VnPay, InvoiceStatus.Paid, 600_000m, dec11Vn, dec11Vn),
            CreateInvoice(m2.Id, SubscriptionKind.Hv, PaymentMethod.Cash, InvoiceStatus.Paid, 400_000m, dec12Vn, dec12Vn),
            // BR-24: Các trạng thái không phải Paid phải bị loại trừ hoàn toàn.
            CreateInvoice(m1.Id, SubscriptionKind.Hv, PaymentMethod.VnPay, InvoiceStatus.Pending, 9_999_000m, null, dec12Vn),
            CreateInvoice(m2.Id, SubscriptionKind.Pt, PaymentMethod.VnPay, InvoiceStatus.Failed, 5_000_000m, dec12Vn, dec12Vn),
            CreateInvoice(m2.Id, SubscriptionKind.Pt, PaymentMethod.Cash, InvoiceStatus.Expired, 3_000_000m, dec12Vn, dec12Vn)
        );

        // Check-in 2026-12-11 23:30Z = 2026-12-12 06:30+07 => khung giờ 06:00 VN
        // Check-in 2026-12-12 11:15Z = 2026-12-12 18:15+07 => khung giờ 18:00 VN
        // Check-in Rejected bị loại trừ
        db.CheckinLogs.AddRange(
            new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = m1.Id,
                Method = CheckinMethod.Qr,
                Status = CheckinStatus.Success,
                VietnamDate = new DateOnly(2026, 12, 12),
                CheckedInAt = new DateTimeOffset(2026, 12, 11, 23, 30, 0, TimeSpan.Zero)
            },
            new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = m2.Id,
                Method = CheckinMethod.Qr,
                Status = CheckinStatus.Success,
                VietnamDate = new DateOnly(2026, 12, 12),
                CheckedInAt = new DateTimeOffset(2026, 12, 12, 11, 15, 0, TimeSpan.Zero)
            },
            new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = m2.Id,
                Method = CheckinMethod.Qr,
                Status = CheckinStatus.Rejected,
                RejectReason = "EXPIRED",
                VietnamDate = new DateOnly(2026, 12, 12),
                CheckedInAt = new DateTimeOffset(2026, 12, 12, 11, 20, 0, TimeSpan.Zero)
            });

        await db.SaveChangesAsync();

        var (dashboard, _, _) = CreateServices(db, clock);
        var kpi = await dashboard.GetKpiAsync(new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 13));

        Assert.Equal(1_000_000m, kpi.TotalRevenueVnd);
        Assert.Equal(600_000m, kpi.VnPayRevenueVnd);
        Assert.Equal(400_000m, kpi.CashRevenueVnd);
        Assert.Equal(2, kpi.PaidInvoicesCount);

        // 2 hội viên HV có Paid invoice, trong đó 1 hội viên (m1) có >= 2 hóa đơn Paid => 50%
        Assert.Equal(2, kpi.TotalDistinctPayingMembers);
        Assert.Equal(1, kpi.RenewedMembersCount);
        Assert.Equal(50m, kpi.RenewalRatePercent);

        // Chuỗi doanh thu ngày theo múi giờ Việt Nam
        Assert.Equal(3, kpi.DailyRevenues.Count);
        Assert.Equal(600_000m, kpi.DailyRevenues.Single(d => d.Date == new DateOnly(2026, 12, 11)).VnPayRevenueVnd);
        Assert.Equal(400_000m, kpi.DailyRevenues.Single(d => d.Date == new DateOnly(2026, 12, 12)).CashRevenueVnd);
        Assert.Equal(0m, kpi.DailyRevenues.Single(d => d.Date == new DateOnly(2026, 12, 13)).TotalRevenueVnd);

        // Mật độ giờ cao điểm đủ 18 khung 05..22
        Assert.Equal(18, kpi.PeakHours.Count);
        Assert.Equal(5, kpi.PeakHours[0].Hour);
        Assert.Equal(22, kpi.PeakHours[^1].Hour);
        Assert.Equal(1, kpi.PeakHours.Single(h => h.Hour == 6).CheckinCount);
        Assert.Equal(1, kpi.PeakHours.Single(h => h.Hour == 18).CheckinCount);
        Assert.Equal(2, kpi.TotalCheckinsInRange);
    }

    [Fact]
    public async Task ExportReportAsync_CsvAndXlsx_ProduceValidFilesWithoutPiiAndLogAudit()
    {
        var baseUtc = new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(baseUtc);
        await using var db = CreateDbContext();

        var admin = CreateUser(UserRole.Admin, baseUtc, "Quản trị viên A");
        var member = CreateUser(UserRole.Member, baseUtc, "Lê Bí Mật", "bimat@example.com", "0909123456");
        db.Users.AddRange(admin, member);
        db.Subscriptions.Add(CreateHvSub(member.Id, baseUtc.AddDays(-20), baseUtc.AddDays(5)));
        db.Invoices.Add(CreateInvoice(member.Id, SubscriptionKind.Hv, PaymentMethod.Cash, InvoiceStatus.Paid, 750_000m, baseUtc.AddDays(-1), baseUtc.AddDays(-1)));
        db.CheckinLogs.Add(new CheckinLog
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Method = CheckinMethod.Qr,
            Status = CheckinStatus.Success,
            VietnamDate = new DateOnly(2026, 12, 5),
            CheckedInAt = baseUtc.AddDays(-10)
        });
        await db.SaveChangesAsync();

        var (dashboard, churn, _) = CreateServices(db, clock);
        await churn.RunDailyRuleAssessmentAsync(new DateOnly(2026, 12, 15));

        // 1. Xuất CSV UTF-8 BOM
        var csv = await dashboard.ExportReportAsync(
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 15),
            "csv",
            admin.Id,
            "127.0.0.1");

        Assert.True(csv.Content.Length > 3);
        Assert.Equal(0xEF, csv.Content[0]);
        Assert.Equal(0xBB, csv.Content[1]);
        Assert.Equal(0xBF, csv.Content[2]);
        var csvText = Encoding.UTF8.GetString(csv.Content, 3, csv.Content.Length - 3);
        Assert.Contains("Doanh thu thực thu", csvText);
        Assert.Contains("750000", csvText);
        Assert.Contains(ChurnService.FormatMaskedCode(member.Id), csvText);
        Assert.DoesNotContain("Lê Bí Mật", csvText);
        Assert.DoesNotContain("bimat@example.com", csvText);
        Assert.DoesNotContain("0909123456", csvText);

        // 2. Xuất XLSX chuẩn OOXML ZIP
        var xlsx = await dashboard.ExportReportAsync(
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 15),
            "xlsx",
            admin.Id,
            "127.0.0.1");

        Assert.Equal(SimpleXlsxBuilder.ContentType, xlsx.ContentType);
        Assert.True(xlsx.Content.Length > 4);
        Assert.Equal(0x50, xlsx.Content[0]); // P
        Assert.Equal(0x4B, xlsx.Content[1]); // K
        Assert.Equal(0x03, xlsx.Content[2]);
        Assert.Equal(0x04, xlsx.Content[3]);

        using var ms = new MemoryStream(xlsx.Content);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
        var worksheetEntries = zip.Entries
            .Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal))
            .OrderBy(e => e.FullName)
            .ToList();
        Assert.Equal(4, worksheetEntries.Count);

        using var wbReader = new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open(), Encoding.UTF8);
        var wbXml = await wbReader.ReadToEndAsync();
        Assert.Contains("Tổng quan KPI", wbXml);
        Assert.Contains("Doanh thu ngày", wbXml);
        Assert.Contains("Giờ cao điểm", wbXml);
        Assert.Contains("Nguy cơ bỏ tập", wbXml);

        using var sheet1Reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open(), Encoding.UTF8);
        var sheet1Xml = await sheet1Reader.ReadToEndAsync();
        Assert.Contains("Doanh thu thực thu (VNĐ)", sheet1Xml);

        using var sheet4Reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet4.xml")!.Open(), Encoding.UTF8);
        var sheet4Xml = await sheet4Reader.ReadToEndAsync();
        Assert.Contains(ChurnService.FormatMaskedCode(member.Id), sheet4Xml);
        Assert.DoesNotContain("Lê Bí Mật", sheet4Xml);
        Assert.DoesNotContain("bimat@example.com", sheet4Xml);

        // 3. Định dạng không hợp lệ bị từ chối 400
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            dashboard.ExportReportAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15), "pdf", admin.Id, null));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_EXPORT_FORMAT", ex.Code);

        // 4. Nhật ký kiểm toán ADMIN_REPORT_EXPORTED
        var auditLogs = await db.EventLogs
            .Where(e => e.Action == "ADMIN_REPORT_EXPORTED")
            .ToListAsync();
        Assert.Equal(2, auditLogs.Count);
        Assert.All(auditLogs, log => Assert.Equal(admin.Id, log.ActorId));
    }

    [Fact]
    public async Task ChurnWorkflow_MasksPii_AuditsDetailView_EnforcesRetentionRateLimit_AndIsIdempotent()
    {
        var baseUtc = new DateTimeOffset(2026, 12, 20, 1, 0, 0, TimeSpan.Zero); // 08:00+07
        var today = new DateOnly(2026, 12, 20);
        var clock = new FakeTimeProvider(baseUtc);
        await using var db = CreateDbContext();

        var admin = CreateUser(UserRole.Admin, baseUtc, "Admin Chính");
        var inactiveMember = CreateUser(UserRole.Member, baseUtc, "Phạm Vắng Mặt", "vang@test.local", "0912345678");
        var activeWorkoutMember = CreateUser(UserRole.Member, baseUtc, "Hoàng Chăm Tập", "cham@test.local", "0987654321");
        db.Users.AddRange(admin, inactiveMember, activeWorkoutMember);

        // inactiveMember: vắng mặt 8 ngày, có 2 lượt check-in tuần trước (prev7) và gói còn 5 ngày => score 50 + 20 + 15 = 85 (High)
        db.Subscriptions.Add(CreateHvSub(inactiveMember.Id, baseUtc.AddDays(-25), baseUtc.AddDays(5)));
        db.CheckinLogs.AddRange(
            new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = inactiveMember.Id,
                Method = CheckinMethod.Qr,
                Status = CheckinStatus.Success,
                VietnamDate = today.AddDays(-8),
                CheckedInAt = baseUtc.AddDays(-8)
            },
            new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = inactiveMember.Id,
                Method = CheckinMethod.Qr,
                Status = CheckinStatus.Success,
                VietnamDate = today.AddDays(-11),
                CheckedInAt = baseUtc.AddDays(-11)
            });

        // activeWorkoutMember: check-in cũ 20 ngày nhưng có WorkoutSession cách đây 2 ngày => DaysSinceLastActivity == 2 (Low)
        db.Subscriptions.Add(CreateHvSub(activeWorkoutMember.Id, baseUtc.AddDays(-30), baseUtc.AddDays(30)));
        db.CheckinLogs.Add(new CheckinLog
        {
            Id = Guid.NewGuid(),
            MemberId = activeWorkoutMember.Id,
            Method = CheckinMethod.Qr,
            Status = CheckinStatus.Success,
            VietnamDate = today.AddDays(-20),
            CheckedInAt = baseUtc.AddDays(-20)
        });
        db.WorkoutSessions.Add(new WorkoutSession
        {
            Id = Guid.NewGuid(),
            MemberId = activeWorkoutMember.Id,
            StartedAt = baseUtc.AddDays(-2),
            FinishedAt = baseUtc.AddDays(-2).AddHours(1),
            VietnamDate = today.AddDays(-2)
        });

        await db.SaveChangesAsync();

        var (_, churn, _) = CreateServices(db, clock);

        var run1 = await churn.RunDailyRuleAssessmentAsync(today);
        Assert.Equal(2, run1.EvaluatedMembersCount);
        Assert.Equal(1, run1.HighCount);
        Assert.Equal(0, run1.MediumCount);
        Assert.Equal(1, run1.LowCount);

        // Danh sách ẩn danh PII và sắp xếp điểm giảm dần.
        var list = await churn.ListRisksAsync(today);
        Assert.Equal(2, list.TotalCount);
        Assert.Equal(ChurnService.FormatMaskedCode(inactiveMember.Id), list.Items[0].MaskedCode);
        Assert.Equal("High", list.Items[0].RiskLevel);
        Assert.Equal(8, list.Items[0].DaysSinceLastActivity);
        Assert.InRange(list.Items[0].TopReasons.Count, 1, 3);
        Assert.Equal(2, list.Items[1].DaysSinceLastActivity);
        Assert.Equal("Low", list.Items[1].RiskLevel);

        var serializedList = JsonSerializer.Serialize(list);
        Assert.DoesNotContain("Phạm Vắng Mặt", serializedList);
        Assert.DoesNotContain("vang@test.local", serializedList);
        Assert.DoesNotContain("0912345678", serializedList);
        Assert.DoesNotContain(inactiveMember.Id.ToString("D"), serializedList);

        // Xem chi tiết trả PII và bắt buộc ghi CHURN_DETAIL_VIEWED (không lộ PII thô trong metadata_json).
        var targetId = list.Items[0].Id;
        var detail = await churn.GetRiskDetailAsync(targetId, admin.Id, "10.0.0.5");
        Assert.Equal(inactiveMember.Id, detail.MemberId);
        Assert.Equal("Phạm Vắng Mặt", detail.FullName);
        Assert.Equal("vang@test.local", detail.Email);
        Assert.Equal("0912345678", detail.Phone);

        var detailAudit = await db.EventLogs.SingleAsync(e => e.Action == "CHURN_DETAIL_VIEWED");
        Assert.Equal(admin.Id, detailAudit.ActorId);
        Assert.Equal(targetId.ToString("D"), detailAudit.EntityId);
        Assert.DoesNotContain("Phạm Vắng Mặt", detailAudit.MetadataJson);
        Assert.DoesNotContain("vang@test.local", detailAudit.MetadataJson);
        Assert.DoesNotContain("0912345678", detailAudit.MetadataJson);

        // Duyệt & gửi thông báo giữ chân lần 1 thành công.
        var approve1 = await churn.ApproveAndNotifyRetentionAsync(targetId, admin.Id, "Phòng tập tặng bạn 1 buổi tư vấn lại lộ trình!");
        Assert.Equal(targetId, approve1.AssessmentId);
        Assert.Equal(admin.Id, approve1.AdminApprovedByUserId);
        Assert.True(approve1.NotificationId > 0);

        // Lần 2 trong vòng 7 ngày bị chặn 429 RETENTION_RATE_LIMITED.
        clock.Advance(TimeSpan.FromDays(3));
        var rateEx = await Assert.ThrowsAsync<DomainException>(() =>
            churn.ApproveAndNotifyRetentionAsync(targetId, admin.Id, "Nhắc lần 2"));
        Assert.Equal(429, rateEx.StatusCode);
        Assert.Equal("RETENTION_RATE_LIMITED", rateEx.Code);

        // Chạy lại đánh giá cùng ngày là idempotent (không sinh bản ghi trùng, giữ nguyên phê duyệt).
        await churn.RunDailyRuleAssessmentAsync(today);
        var countForDay = await db.ChurnRiskAssessments.CountAsync(a => a.AssessmentDate == today);
        Assert.Equal(2, countForDay);
        var reloaded = await db.ChurnRiskAssessments.SingleAsync(a => a.Id == targetId);
        Assert.NotNull(reloaded.AdminApprovedAt);
        Assert.Equal(admin.Id, reloaded.AdminApprovedByUserId);
    }

    [Fact]
    public async Task GetMlGateStatusAsync_ReturnsHonestIneligibleStatusWithRealCountsAndNullMetrics()
    {
        var baseUtc = new DateTimeOffset(2026, 12, 20, 1, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(baseUtc);
        await using var db = CreateDbContext();

        var m1 = CreateUser(UserRole.Member, baseUtc, "HV 1");
        var m2 = CreateUser(UserRole.Member, baseUtc, "HV 2");
        db.Users.AddRange(m1, m2);

        // m1 đang hoạt động 2 tháng, m2 đã hết hạn không gia hạn (1 mẫu churn).
        db.Subscriptions.AddRange(
            CreateHvSub(m1.Id, baseUtc.AddMonths(-2).AddDays(-3), baseUtc.AddDays(15), SubscriptionRecordStatus.Active),
            CreateHvSub(m2.Id, baseUtc.AddMonths(-1).AddDays(-10), baseUtc.AddDays(-5), SubscriptionRecordStatus.Expired));
        await db.SaveChangesAsync();

        var (_, churn, _) = CreateServices(db, clock);
        var gate = await churn.GetMlGateStatusAsync();

        Assert.False(gate.IsEligible);
        Assert.Equal("RuleBased", gate.CurrentMode);
        Assert.Equal(2, gate.MonthsOfData);
        Assert.Equal(2, gate.DistinctMembers);
        Assert.Equal(1, gate.ChurnSampleCount);
        Assert.Null(gate.LatestAuc);
        Assert.Null(gate.LatestRecall);
        Assert.Null(gate.LatestPrecision);
        Assert.Null(gate.LatestFprGap);
        Assert.Equal(7, gate.Criteria.Count);
        Assert.Contains(gate.Criteria, c => c.Key == "AUC" && !c.Passed && c.ActualDisplay == "Chưa có mô hình");
    }

    [Fact]
    public void ChurnRuleEngine_And_MlGateEvaluator_EnforceThresholdsAndMaxReasons()
    {
        var maxReasons = ChurnRuleEngine.Evaluate(new ChurnRuleInput(
            DaysSinceLastActivity: 20,
            CheckinsLast7Days: 0,
            CheckinsPrev7Days: 3,
            DaysUntilHvExpiry: 2));

        Assert.Equal(100m, maxReasons.RiskScore);
        Assert.Equal(ChurnRiskLevel.High, maxReasons.RiskLevel);
        Assert.Equal(3, maxReasons.TopReasons.Count);

        var passedGate = ChurnMlGateEvaluator.Evaluate(
            new ChurnMlGateMetrics(
                MonthsOfData: 6,
                DistinctMembers: 300,
                ChurnSampleCount: 50,
                LatestAuc: 0.78m,
                LatestRecall: 0.72m,
                LatestPrecision: 0.68m,
                LatestFprGap: 0.08m),
            DateTimeOffset.UtcNow);

        Assert.True(passedGate.IsEligible);
    }
}
