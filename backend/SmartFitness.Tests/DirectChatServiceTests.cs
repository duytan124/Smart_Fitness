using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.DTOs.Chat;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class DirectChatServiceTests
{
    private sealed class FakeTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class RecordingChatRealtimeNotifier : IChatRealtimeNotifier
    {
        public List<(Guid ThreadId, DirectChatMessageDto Message)> Messages { get; } = [];
        public List<(Guid ThreadId, bool IsReadOnly, string? Reason)> ReadOnlyChanges { get; } = [];

        public Task NotifyMessageAsync(
            Guid threadId,
            DirectChatMessageDto message,
            CancellationToken ct = default)
        {
            Messages.Add((threadId, message));
            return Task.CompletedTask;
        }

        public Task NotifyThreadReadOnlyChangedAsync(
            Guid threadId,
            bool isReadOnly,
            string? reason,
            CancellationToken ct = default)
        {
            ReadOnlyChanges.Add((threadId, isReadOnly, reason));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeFileStorage : IFileStorage
    {
        public List<(string Key, string ContentType, long Length)> Uploads { get; } = [];

        public Task<string> UploadAsync(
            string objectKey,
            Stream content,
            string contentType,
            CancellationToken ct = default)
        {
            Uploads.Add((objectKey, contentType, content.Length));
            return Task.FromResult(objectKey);
        }

        public Task<string> GetUrlAsync(
            string objectKey,
            TimeSpan? expiry = null,
            CancellationToken ct = default) =>
            Task.FromResult($"https://storage.local/{objectKey}");

        public Task DeleteAsync(string objectKey, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed record SeededGraph(
        User Staff,
        User Member,
        User OtherMember,
        User Pt1,
        User Pt2,
        User OtherPt,
        Subscription HvSubscription,
        Subscription PtSubscription);

    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"direct_chat_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static async Task<SeededGraph> SeedAsync(
        SmartFitnessDbContext db,
        DateTimeOffset nowUtc,
        int hvMonths = 6,
        int ptTotalSessions = 12,
        int ptUsedSessions = 0)
    {
        var staff = new User
        {
            Id = Guid.NewGuid(),
            Email = $"staff_{Guid.NewGuid():N}@test.local",
            FullName = "Lễ Tân Hoa",
            PasswordHash = "hash",
            Role = UserRole.Staff,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = $"member_{Guid.NewGuid():N}@test.local",
            FullName = "Hội Viên Minh",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var otherMember = new User
        {
            Id = Guid.NewGuid(),
            Email = $"other_member_{Guid.NewGuid():N}@test.local",
            FullName = "Hội Viên Khác",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt1 = new User
        {
            Id = Guid.NewGuid(),
            Email = $"pt1_{Guid.NewGuid():N}@test.local",
            FullName = "HLV Một",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt2 = new User
        {
            Id = Guid.NewGuid(),
            Email = $"pt2_{Guid.NewGuid():N}@test.local",
            FullName = "HLV Hai",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var otherPt = new User
        {
            Id = Guid.NewGuid(),
            Email = $"pt3_{Guid.NewGuid():N}@test.local",
            FullName = "HLV Ba",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt1Profile = new PtProfile
        {
            UserId = pt1.Id,
            Tier = PtTier.Senior,
            BaseSalaryVnd = 8_000_000m,
            SessionRateVnd = 250_000m,
            CommissionPercent = 12m,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt2Profile = new PtProfile
        {
            UserId = pt2.Id,
            Tier = PtTier.Junior,
            BaseSalaryVnd = 6_000_000m,
            SessionRateVnd = 180_000m,
            CommissionPercent = 8m,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var hvPlan = new MembershipPlan
        {
            Id = Guid.NewGuid(),
            Name = $"Gói Hội Viên {hvMonths} Tháng",
            DurationDays = hvMonths * 30,
            DurationMonths = hvMonths,
            PriceVnd = 3_000_000m,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var ptPackage = new PtPackage
        {
            Id = Guid.NewGuid(),
            Name = "Gói PT 1-1 12 Buổi",
            TotalSessions = ptTotalSessions,
            ValidityDays = 90,
            PriceVnd = 6_000_000m,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var hvSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Hv,
            MembershipPlanId = hvPlan.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-10),
            EndAt = nowUtc.AddDays(hvMonths * 30),
            DurationMonthsSnapshot = hvMonths,
            FreezeUsed = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var ptSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = ptPackage.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddDays(85),
            TotalSessions = ptTotalSessions,
            UsedSessions = ptUsedSessions,
            HeldSessions = 0,
            AssignedPtId = pt1.Id,
            SellerPtId = pt1.Id,
            CommissionRateSnapshot = 12m,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(staff, member, otherMember, pt1, pt2, otherPt);
        db.PtProfiles.AddRange(pt1Profile, pt2Profile);
        db.MembershipPlans.Add(hvPlan);
        db.PtPackages.Add(ptPackage);
        db.Subscriptions.AddRange(hvSub, ptSub);
        await db.SaveChangesAsync();

        return new SeededGraph(staff, member, otherMember, pt1, pt2, otherPt, hvSub, ptSub);
    }

    private static (
        DirectChatService ChatService,
        SubscriptionActionService ActionService,
        RecordingChatRealtimeNotifier Notifier,
        FakeFileStorage Storage) BuildServices(
        SmartFitnessDbContext db,
        TimeProvider? timeProvider = null)
    {
        var eventLogs = new EventLogService(db);
        var gateService = new DatabaseSubscriptionGateService(db);
        var notifier = new RecordingChatRealtimeNotifier();
        var storage = new FakeFileStorage();

        var chatService = new DirectChatService(
            db,
            gateService,
            notifier,
            storage,
            eventLogs,
            timeProvider);

        var freezeHooks = new ISubscriptionFreezeHook[]
        {
            new PtBookingFreezeHook(db, eventLogs),
            new DirectChatFreezeHook(db, notifier, timeProvider)
        };

        var reassignmentHooks = new IPtReassignmentHook[]
        {
            new DirectChatPtReassignmentHook(db, gateService, notifier, timeProvider)
        };

        var actionService = new SubscriptionActionService(
            db,
            eventLogs,
            freezeHooks,
            reassignmentHooks,
            chatRealtimeNotifier: notifier);

        return (chatService, actionService, notifier, storage);
    }

    [Fact]
    public async Task MemberAndPt_CanEnsureThreadSendReceiveAndNotifyRealtime()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedAsync(db, nowUtc);
        var (chatService, _, notifier, _) = BuildServices(db);

        var thread1 = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Member.Id,
            UserRole.Member,
            subscriptionId: null);
        var thread2 = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Pt1.Id,
            UserRole.PT,
            subscriptionId: seed.PtSubscription.Id);

        Assert.Equal(thread1.Id, thread2.Id);
        Assert.False(thread1.IsReadOnly);
        Assert.Equal(seed.Member.FullName, thread1.MemberName);
        Assert.Equal(seed.Pt1.FullName, thread1.PtName);

        var memberMsg = await chatService.SendMessageAsync(
            seed.Member.Id,
            UserRole.Member,
            thread1.Id,
            "Chào HLV, tối nay mình tập nhóm cơ nào ạ?",
            null);

        var ptMsg = await chatService.SendMessageAsync(
            seed.Pt1.Id,
            UserRole.PT,
            thread1.Id,
            "Tối nay tập thân trên và core nhé!",
            null);

        Assert.Equal(2, notifier.Messages.Count);
        Assert.Equal(memberMsg.Id, notifier.Messages[0].Message.Id);
        Assert.Equal(ptMsg.Id, notifier.Messages[1].Message.Id);
        Assert.Equal(thread1.Id, notifier.Messages[0].ThreadId);

        var history = await chatService.GetMessagesAsync(
            seed.Member.Id,
            UserRole.Member,
            thread1.Id,
            beforeId: null,
            limit: 20);

        Assert.Equal(2, history.Items.Count);
        Assert.True(history.Items[0].Id < history.Items[1].Id);
        Assert.False(history.HasMore);

        // Đảm bảo không ghi nội dung tin nhắn thô vào event_logs
        var logs = await db.EventLogs.AsNoTracking().ToListAsync();
        Assert.NotEmpty(logs);
        Assert.DoesNotContain(logs, l => l.MetadataJson.Contains("thân trên", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(logs, l => l.MetadataJson.Contains("nhóm cơ", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task UnrelatedThirdParty_IsBlockedWith403_AndEmptyOrUnsafeMessagesRejected()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedAsync(db, nowUtc);
        var (chatService, _, _, _) = BuildServices(db);

        var thread = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Member.Id,
            UserRole.Member,
            seed.PtSubscription.Id);

        Assert.False(await chatService.IsThreadParticipantAsync(seed.OtherMember.Id, UserRole.Member, thread.Id));
        Assert.False(await chatService.IsThreadParticipantAsync(seed.OtherPt.Id, UserRole.PT, thread.Id));
        Assert.True(await chatService.IsThreadParticipantAsync(seed.Member.Id, UserRole.Member, thread.Id));
        Assert.True(await chatService.IsThreadParticipantAsync(seed.Pt1.Id, UserRole.PT, thread.Id));

        var exReadMember = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.GetMessagesAsync(seed.OtherMember.Id, UserRole.Member, thread.Id, null, 20));
        Assert.Equal(403, exReadMember.StatusCode);

        var exSendPt = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(seed.OtherPt.Id, UserRole.PT, thread.Id, "Xin chào", null));
        Assert.Equal(403, exSendPt.StatusCode);

        var exEnsure = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.EnsureThreadForSubscriptionAsync(seed.OtherMember.Id, UserRole.Member, seed.PtSubscription.Id));
        Assert.Equal(403, exEnsure.StatusCode);

        var exEmpty = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(seed.Member.Id, UserRole.Member, thread.Id, "   ", null));
        Assert.Equal(400, exEmpty.StatusCode);
        Assert.Equal("EMPTY_CHAT_MESSAGE", exEmpty.Code);

        var exJsUrl = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(seed.Member.Id, UserRole.Member, thread.Id, null, "javascript:alert(1)"));
        Assert.Equal(400, exJsUrl.StatusCode);
        Assert.Equal("INVALID_IMAGE_URL", exJsUrl.Code);

        var exAdminSend = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(seed.Staff.Id, UserRole.Admin, thread.Id, "Test", null));
        Assert.Equal(403, exAdminSend.StatusCode);
    }

    [Fact]
    public void MediaUploadValidator_ValidateChatImage_AcceptsValidSignaturesAndRejectsInvalidOrOversized()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        byte[] webp = [.. Encoding.ASCII.GetBytes("RIFF"), 0x24, 0x00, 0x00, 0x00, .. Encoding.ASCII.GetBytes("WEBP")];
        byte[] bogus = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

        var jpgRes = MediaUploadValidator.ValidateChatImage("photo.jpg", jpeg.Length, jpeg);
        Assert.Equal("image/jpeg", jpgRes.ContentType);

        var jpegRes = MediaUploadValidator.ValidateChatImage("photo.JPEG", jpeg.Length, jpeg);
        Assert.Equal("image/jpeg", jpegRes.ContentType);

        var pngRes = MediaUploadValidator.ValidateChatImage("form.png", png.Length, png);
        Assert.Equal(".png", pngRes.Extension);
        Assert.Equal("image/png", pngRes.ContentType);

        var webpRes = MediaUploadValidator.ValidateChatImage("check.webp", webp.Length, webp);
        Assert.Equal(".webp", webpRes.Extension);
        Assert.Equal("image/webp", webpRes.ContentType);

        var exeEx = Assert.Throws<DomainException>(() =>
            MediaUploadValidator.ValidateChatImage("malware.exe", bogus.Length, bogus));
        Assert.Equal(400, exeEx.StatusCode);
        Assert.Equal("INVALID_IMAGE_FILE", exeEx.Code);

        var spoofedPng = Assert.Throws<DomainException>(() =>
            MediaUploadValidator.ValidateChatImage("fake.png", bogus.Length, bogus));
        Assert.Equal(400, spoofedPng.StatusCode);
        Assert.Equal("INVALID_IMAGE_FILE", spoofedPng.Code);

        var emptyEx = Assert.Throws<DomainException>(() =>
            MediaUploadValidator.ValidateChatImage("empty.png", 0, []));
        Assert.Equal(400, emptyEx.StatusCode);

        var oversizedEx = Assert.Throws<DomainException>(() =>
            MediaUploadValidator.ValidateChatImage(
                "huge.png",
                MediaUploadValidator.MaxChatImageBytes + 1,
                png));
        Assert.Equal(413, oversizedEx.StatusCode);
        Assert.Equal("FILE_TOO_LARGE", oversizedEx.Code);
    }

    [Fact]
    public async Task UploadImageMessage_StoresValidImageAndSkipsStorageWhenReadOnly()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedAsync(db, nowUtc);
        var (chatService, _, notifier, storage) = BuildServices(db);

        var thread = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Member.Id,
            UserRole.Member,
            seed.PtSubscription.Id);

        byte[] pngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02];
        await using (var stream = new MemoryStream(pngBytes))
        {
            var msg = await chatService.UploadImageMessageAsync(
                seed.Member.Id,
                UserRole.Member,
                thread.Id,
                "posture.png",
                pngBytes.Length,
                stream,
                "Nhờ HLV xem tư thế squat giúp mình");

            Assert.NotNull(msg.ImageUrl);
            Assert.Contains(".png", msg.ImageUrl);
            Assert.Single(storage.Uploads);
            Assert.Single(notifier.Messages);
        }

        // Chuyển gói PT sang hết buổi -> upload phải bị chặn TRƯỚC khi gọi IFileStorage
        seed.PtSubscription.UsedSessions = seed.PtSubscription.TotalSessions!.Value;
        await db.SaveChangesAsync();

        await using (var stream2 = new MemoryStream(pngBytes))
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() =>
                chatService.UploadImageMessageAsync(
                    seed.Member.Id,
                    UserRole.Member,
                    thread.Id,
                    "posture2.png",
                    pngBytes.Length,
                    stream2));

            Assert.Equal(403, ex.StatusCode);
            Assert.Equal("CHAT_READ_ONLY", ex.Code);
            Assert.Single(storage.Uploads); // Không upload thêm!
        }
    }

    [Fact]
    public async Task X03_SwitchPt_TurnsOldThreadReadOnlyPreservingHistory_AndCreatesWritableNewThread()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedAsync(db, nowUtc);
        var (chatService, actionService, notifier, _) = BuildServices(db);

        var oldThread = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Member.Id,
            UserRole.Member,
            seed.PtSubscription.Id);

        await chatService.SendMessageAsync(
            seed.Member.Id,
            UserRole.Member,
            oldThread.Id,
            "Tin nhắn cũ với HLV Một",
            null);

        await actionService.SwitchPtAsync(
            seed.PtSubscription.Id,
            seed.Staff.Id,
            new SwitchPtRequest(seed.Pt2.Id, "Hội viên muốn đổi sang ca tối cùng HLV Hai"));

        // Đảm bảo thông báo SignalR chỉ đọc cho luồng PT1
        Assert.Contains(
            notifier.ReadOnlyChanges,
            e => e.ThreadId == oldThread.Id && e.IsReadOnly && e.Reason == DirectChatService.ReasonPtReassigned);

        // Lịch sử luồng cũ vẫn đọc được (BR-36)
        var oldHistory = await chatService.GetMessagesAsync(
            seed.Member.Id,
            UserRole.Member,
            oldThread.Id,
            null,
            20);
        Assert.True(oldHistory.Thread.IsReadOnly);
        Assert.Equal(DirectChatService.ReasonPtReassigned, oldHistory.Thread.ReadOnlyReason);
        Assert.Single(oldHistory.Items);
        Assert.Equal("Tin nhắn cũ với HLV Một", oldHistory.Items[0].Text);

        // Gửi tin nhắn vào luồng cũ bị chặn 403 CHAT_READ_ONLY
        var sendOldEx = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(seed.Member.Id, UserRole.Member, oldThread.Id, "Thử gửi lại", null));
        Assert.Equal(403, sendOldEx.StatusCode);
        Assert.Equal("CHAT_READ_ONLY", sendOldEx.Code);

        // Luồng mới với PT2 đã được tạo và có thể gửi nhận bình thường
        var threads = await chatService.ListThreadsAsync(seed.Member.Id, UserRole.Member);
        Assert.Equal(2, threads.Count);
        var newThread = Assert.Single(threads, t => t.PtId == seed.Pt2.Id);
        Assert.False(newThread.IsReadOnly);

        var newMsg = await chatService.SendMessageAsync(
            seed.Member.Id,
            UserRole.Member,
            newThread.Id,
            "Xin chào HLV Hai!",
            null);
        Assert.Equal(newThread.Id, newMsg.ThreadId);
    }

    [Fact]
    public async Task X02_FreezeAndEarlyUnfreeze_LocksThenRestoresDirectChatThread()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var todayVn = VietnamTime.Today;
        var seed = await SeedAsync(db, nowUtc, hvMonths: 6);
        var (chatService, actionService, notifier, _) = BuildServices(db);

        var thread = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Member.Id,
            UserRole.Member,
            seed.PtSubscription.Id);

        await chatService.SendMessageAsync(
            seed.Member.Id,
            UserRole.Member,
            thread.Id,
            "Trước khi bảo lưu",
            null);

        // Bảo lưu gói HV
        await actionService.FreezeSubscriptionAsync(
            seed.HvSubscription.Id,
            seed.Staff.Id,
            new FreezeSubscriptionRequest(
                StartDate: todayVn,
                EndDate: todayVn.AddDays(6),
                Reason: "Đi công tác nước ngoài"));

        Assert.Contains(
            notifier.ReadOnlyChanges,
            e => e.ThreadId == thread.Id && e.IsReadOnly && e.Reason == DirectChatService.ReasonMembershipFrozen);

        // Trong thời gian bảo lưu: vẫn đọc lịch sử cũ được, nhưng gửi tin bị chặn 403 CHAT_READ_ONLY
        var frozenHistory = await chatService.GetMessagesAsync(
            seed.Member.Id,
            UserRole.Member,
            thread.Id,
            null,
            20);
        Assert.True(frozenHistory.Thread.IsReadOnly);
        Assert.Single(frozenHistory.Items);

        var frozenSendEx = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(seed.Pt1.Id, UserRole.PT, thread.Id, "Nhắn lúc bảo lưu", null));
        Assert.Equal(403, frozenSendEx.StatusCode);
        Assert.Equal("CHAT_READ_ONLY", frozenSendEx.Code);

        // Mở lại sớm gói HV -> tự động khôi phục quyền gửi tin nhắn khi kiểm tra lại
        await actionService.UnfreezeSubscriptionAsync(seed.HvSubscription.Id, seed.Staff.Id);

        var restoredMsg = await chatService.SendMessageAsync(
            seed.Member.Id,
            UserRole.Member,
            thread.Id,
            "Đã quay lại phòng tập!",
            null);
        Assert.Equal("Đã quay lại phòng tập!", restoredMsg.Text);

        Assert.Contains(
            notifier.ReadOnlyChanges,
            e => e.ThreadId == thread.Id && !e.IsReadOnly && e.Reason is null);
    }

    [Fact]
    public async Task DepletedOrExpiredPtSubscription_TurnsThreadReadOnly()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedAsync(db, nowUtc, ptTotalSessions: 10, ptUsedSessions: 10);
        var (chatService, _, _, _) = BuildServices(db);

        var depletedThread = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Member.Id,
            UserRole.Member,
            seed.PtSubscription.Id);

        Assert.True(depletedThread.IsReadOnly);
        Assert.Equal(DirectChatService.ReasonPtDepleted, depletedThread.ReadOnlyReason);

        var depletedEx = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(seed.Member.Id, UserRole.Member, depletedThread.Id, "Xin chào", null));
        Assert.Equal(403, depletedEx.StatusCode);
        Assert.Equal("CHAT_READ_ONLY", depletedEx.Code);

        // Chuyển sang gói hết hạn (còn buổi nhưng quá EndAt)
        seed.PtSubscription.UsedSessions = 2;
        seed.PtSubscription.EndAt = nowUtc.AddMinutes(-5);
        await db.SaveChangesAsync();

        var expiredHistory = await chatService.GetMessagesAsync(
            seed.Member.Id,
            UserRole.Member,
            depletedThread.Id,
            null,
            20);
        Assert.True(expiredHistory.Thread.IsReadOnly);
        Assert.Equal(DirectChatService.ReasonPtExpired, expiredHistory.Thread.ReadOnlyReason);
    }

    [Fact]
    public async Task CursorPagination_ReturnsAscendingPagesWithAccurateHasMoreAndNextBeforeId()
    {
        await using var db = CreateDbContext();
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero));
        var seed = await SeedAsync(db, fakeTime.GetUtcNow());
        var (chatService, _, _, _) = BuildServices(db, fakeTime);

        var thread = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Member.Id,
            UserRole.Member,
            seed.PtSubscription.Id);

        for (var i = 1; i <= 25; i++)
        {
            fakeTime.Advance(TimeSpan.FromSeconds(1));
            await chatService.SendMessageAsync(
                i % 2 == 0 ? seed.Pt1.Id : seed.Member.Id,
                i % 2 == 0 ? UserRole.PT : UserRole.Member,
                thread.Id,
                $"Tin nhắn #{i}",
                null);
        }

        var page1 = await chatService.GetMessagesAsync(seed.Member.Id, UserRole.Member, thread.Id, null, 10);
        Assert.Equal(10, page1.Items.Count);
        Assert.True(page1.HasMore);
        Assert.Equal("Tin nhắn #16", page1.Items[0].Text);
        Assert.Equal("Tin nhắn #25", page1.Items[^1].Text);
        Assert.Equal(page1.Items[0].Id, page1.NextBeforeId);

        var page2 = await chatService.GetMessagesAsync(
            seed.Member.Id,
            UserRole.Member,
            thread.Id,
            page1.NextBeforeId,
            10);
        Assert.Equal(10, page2.Items.Count);
        Assert.True(page2.HasMore);
        Assert.Equal("Tin nhắn #6", page2.Items[0].Text);
        Assert.Equal("Tin nhắn #15", page2.Items[^1].Text);

        var page3 = await chatService.GetMessagesAsync(
            seed.Member.Id,
            UserRole.Member,
            thread.Id,
            page2.NextBeforeId,
            10);
        Assert.Equal(5, page3.Items.Count);
        Assert.False(page3.HasMore);
        Assert.Null(page3.NextBeforeId);
        Assert.Equal("Tin nhắn #1", page3.Items[0].Text);
        Assert.Equal("Tin nhắn #5", page3.Items[^1].Text);
    }

    [Fact]
    public async Task MultipleSubscriptionsWithSamePt_ShareUnifiedSessionAndMergedScrollHistory()
    {
        await using var db = CreateDbContext();
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 25, 4, 23, 0, TimeSpan.Zero));
        var seed = await SeedAsync(db, fakeTime.GetUtcNow());
        var (chatService, _, _, _) = BuildServices(db, fakeTime);

        var firstThread = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Member.Id,
            UserRole.Member,
            seed.PtSubscription.Id);

        await chatService.SendMessageAsync(
            seed.Member.Id,
            UserRole.Member,
            firstThread.Id,
            "aloo a",
            null);

        // Gói PT cũ hết buổi và hội viên mua tiếp gói PT thứ 2 với CÙNG PT (Pt1)
        seed.PtSubscription.UsedSessions = seed.PtSubscription.TotalSessions!.Value;
        seed.PtSubscription.Status = SubscriptionRecordStatus.Depleted;

        fakeTime.Advance(TimeSpan.FromDays(2));
        var secondPtSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = seed.PtSubscription.PtPackageId,
            Status = SubscriptionRecordStatus.Active,
            StartAt = fakeTime.GetUtcNow(),
            EndAt = fakeTime.GetUtcNow().AddDays(90),
            TotalSessions = 12,
            UsedSessions = 0,
            HeldSessions = 0,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CommissionRateSnapshot = 12m,
            CreatedAt = fakeTime.GetUtcNow(),
            UpdatedAt = fakeTime.GetUtcNow()
        };
        db.Subscriptions.Add(secondPtSub);

        // Giả lập trường hợp DB cũ đã từng sinh thêm 1 bản ghi DirectChatThread thứ 2 cho cùng (Member, Pt1)
        var legacySecondThread = new DirectChatThread
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = secondPtSub.Id,
            IsReadOnly = false,
            ReadOnlyReason = null,
            LastMessageAt = fakeTime.GetUtcNow(),
            CreatedAt = fakeTime.GetUtcNow(),
            UpdatedAt = fakeTime.GetUtcNow()
        };
        db.DirectChatThreads.Add(legacySecondThread);
        await db.SaveChangesAsync();

        await chatService.SendMessageAsync(
            seed.Member.Id,
            UserRole.Member,
            legacySecondThread.Id,
            "ssss",
            null);

        var memberThreads = await chatService.ListThreadsAsync(seed.Member.Id, UserRole.Member);
        var unified = Assert.Single(memberThreads);
        Assert.Equal(seed.Pt1.Id, unified.PtId);
        Assert.False(unified.IsReadOnly);
        Assert.Equal("ssss", unified.LastMessagePreview);

        var ptThreads = await chatService.ListThreadsAsync(seed.Pt1.Id, UserRole.PT);
        Assert.Single(ptThreads);

        // Khi mở phiên chung và cuộn lên xem lịch sử, thấy đầy đủ cả tin nhắn cũ ("aloo a") lẫn mới ("ssss")
        var mergedHistory = await chatService.GetMessagesAsync(
            seed.Member.Id,
            UserRole.Member,
            unified.Id,
            beforeId: null,
            limit: 20);

        Assert.Equal(2, mergedHistory.Items.Count);
        Assert.Equal("aloo a", mergedHistory.Items[0].Text);
        Assert.Equal("ssss", mergedHistory.Items[1].Text);
    }

    [Fact]
    public async Task SwitchPt_WithAnotherActiveSubSamePt_KeepsReassignedThreadReadOnly()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedAsync(db, nowUtc);
        var (chatService, actionService, _, _) = BuildServices(db);

        // Tạo gói PT thứ 2 cùng PT1 trong khi gói PT đầu tiên với PT1 vẫn đang còn hiệu lực
        var secondPtSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = seed.PtSubscription.PtPackageId,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc,
            EndAt = nowUtc.AddDays(90),
            TotalSessions = 12,
            UsedSessions = 0,
            HeldSessions = 0,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CommissionRateSnapshot = 12m,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Subscriptions.Add(secondPtSub);
        await db.SaveChangesAsync();

        var switchedSubThread = await chatService.EnsureThreadForSubscriptionAsync(
            seed.Member.Id,
            UserRole.Member,
            secondPtSub.Id);

        await chatService.SendMessageAsync(
            seed.Member.Id,
            UserRole.Member,
            switchedSubThread.Id,
            "Tin nhắn trên gói sắp đổi PT",
            null);

        // Chuyển gói thứ 2 sang PT2 -> luồng của gói thứ 2 với PT1 phải khóa chỉ đọc dù gói thứ 1 với PT1 vẫn đang hoạt động
        await actionService.SwitchPtAsync(
            secondPtSub.Id,
            seed.Staff.Id,
            new SwitchPtRequest(seed.Pt2.Id, "Đổi PT cho gói thứ 2"));

        var sendEx = await Assert.ThrowsAsync<DomainException>(() =>
            chatService.SendMessageAsync(
                seed.Member.Id,
                UserRole.Member,
                switchedSubThread.Id,
                "Không được phép mở khóa lại luồng đã đổi PT",
                null));
        Assert.Equal(403, sendEx.StatusCode);
        Assert.Equal("CHAT_READ_ONLY", sendEx.Code);

        // Gọi ListThreadsAsync cũng không được mở khóa lại luồng đã đổi PT
        await chatService.ListThreadsAsync(seed.Member.Id, UserRole.Member);
        var reloaded = await db.DirectChatThreads.FindAsync(switchedSubThread.Id);
        Assert.True(reloaded!.IsReadOnly);
        Assert.Equal(DirectChatService.ReasonPtReassigned, reloaded.ReadOnlyReason);
    }
}
