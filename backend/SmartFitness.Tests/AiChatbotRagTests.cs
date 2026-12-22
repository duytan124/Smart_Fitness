using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class AiChatbotRagTests
{
    private const string TestEncryptionKey = "unit-test-chatbot-keypool-secret-32b!!";

    private sealed class FakeTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class FakeSubscriptionGateService(Dictionary<Guid, SubscriptionStatus> statuses)
        : ISubscriptionGateService
    {
        public Task<SubscriptionStatus> GetMemberStatusAsync(Guid memberId, CancellationToken ct = default) =>
            Task.FromResult(statuses.TryGetValue(memberId, out var status) ? status : SubscriptionStatus.None);
    }

    private sealed class FakeAiChatClient(Func<AiChatProxyRequest, Task<AiChatClientResult>> handler)
        : IAiChatClient
    {
        public List<AiChatProxyRequest> CapturedRequests { get; } = [];

        public async Task<AiChatClientResult> AskAsync(
            AiChatProxyRequest request,
            CancellationToken ct = default)
        {
            CapturedRequests.Add(request);
            return await handler(request);
        }
    }

    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"ai_chat_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static AiKeyPoolOptions CreateKeyPoolOptions() =>
        new()
        {
            EncryptionKey = TestEncryptionKey,
            CooldownSeconds = 60,
            GeminiModel = "gemini-2.5-flash",
            RoadmapTimeoutSeconds = 20
        };

    private static (AiChatbotService Service, AiKeyPoolService KeyPool, IMemoryCache Cache) CreateServices(
        SmartFitnessDbContext db,
        ISubscriptionGateService gateService,
        IAiChatClient chatClient,
        TimeProvider? timeProvider = null)
    {
        var eventLogs = new EventLogService(db);
        var options = CreateKeyPoolOptions();
        var keyPool = new AiKeyPoolService(db, options, eventLogs, NullLogger<AiKeyPoolService>.Instance);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new AiChatbotService(
            db,
            gateService,
            keyPool,
            chatClient,
            options,
            cache,
            eventLogs,
            timeProvider);
        return (service, keyPool, cache);
    }

    private static async Task<User> SeedUserAsync(
        SmartFitnessDbContext db,
        string email,
        UserRole role = UserRole.Member)
    {
        var nowUtc = VietnamTime.NowUtc;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            FullName = $"Người dùng {email}",
            PasswordHash = "hash",
            Role = role,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task KnowledgeCatalogSeeder_IsIdempotent_SeedsSixPublicAndSixInternal()
    {
        await using var db = CreateDbContext();

        await KnowledgeCatalogSeeder.SeedAsync(db);
        await KnowledgeCatalogSeeder.SeedAsync(db);

        var docs = await db.KnowledgeDocs.AsNoTracking().ToListAsync();
        Assert.Equal(12, docs.Count);
        Assert.Equal(6, docs.Count(d => d.Visibility == KnowledgeVisibility.Public));
        Assert.Equal(6, docs.Count(d => d.Visibility == KnowledgeVisibility.Internal));
    }

    [Fact]
    public async Task TierIsolation_And_FaqCacheIsolation_ActiveVsExpiredMember()
    {
        await using var db = CreateDbContext();
        await KnowledgeCatalogSeeder.SeedAsync(db);

        var activeMember = await SeedUserAsync(db, "active@smartfit.local");
        var expiredMember = await SeedUserAsync(db, "expired@smartfit.local");

        var gate = new FakeSubscriptionGateService(new Dictionary<Guid, SubscriptionStatus>
        {
            [activeMember.Id] = SubscriptionStatus.Active,
            [expiredMember.Id] = SubscriptionStatus.Expired
        });

        var chatClient = new FakeAiChatClient(req =>
        {
            var hasInternalCancel = req.AllowedDocs.Any(d => d.Code == "INT_PT_BOOKING_CANCEL");
            if (hasInternalCancel)
            {
                return Task.FromResult(new AiChatClientResult(
                    Success: true,
                    StatusCode: 200,
                    Payload: new AiChatRawPayload(
                        Answer: "Buổi PT cố định 120 phút. Hủy trước mốc 3 giờ được hoàn buổi tập.",
                        MatchedDocTitles: ["Quy định đặt lịch PT cố định 120 phút & hủy mốc 3 giờ"],
                        IsFallback: false,
                        IsMedicalRefusal: false),
                    Error: null));
            }

            return Task.FromResult(new AiChatClientResult(
                Success: true,
                StatusCode: 200,
                Payload: new AiChatRawPayload(
                    Answer: "Hiện tại mình chưa tìm thấy thông tin phù hợp trong phạm vi gói hiện tại của bạn.",
                    MatchedDocTitles: ["Quy định đặt lịch PT cố định 120 phút & hủy mốc 3 giờ"], // Giả lập cố tình rò tiêu đề Internal
                    IsFallback: true,
                    IsMedicalRefusal: false),
                Error: null));
        });

        var (service, keyPool, _) = CreateServices(db, gate, chatClient);
        await keyPool.AddKeyAsync("gemini", "Key 1", "AIzaSyTestKey1234567890ABCD", activeMember.Id);

        const string question = "Quy định hủy lịch PT trước 3 giờ như thế nào?";

        // 1. Active member hỏi -> nhận kho Full + lưu faq:Full:...
        var activeReply = await service.SendMessageAsync(activeMember.Id, UserRole.Member, question);
        Assert.Equal(AiComplianceConstants.ChatTierFull, activeReply.Tier);
        Assert.Equal("Kho hội viên đầy đủ", activeReply.TierLabel);
        Assert.False(activeReply.FromCache);
        Assert.Contains("120 phút", activeReply.AssistantMessage.Content);
        Assert.Contains("3 giờ", activeReply.AssistantMessage.Content);
        Assert.Single(activeReply.MatchedDocTitles);
        Assert.Equal(12, chatClient.CapturedRequests[0].AllowedDocs.Count);

        // 2. Active member hỏi lại -> trúng cache faq:Full:...
        var activeCached = await service.SendMessageAsync(activeMember.Id, UserRole.Member, question);
        Assert.True(activeCached.FromCache);
        Assert.Single(chatClient.CapturedRequests);

        // 3. Expired member hỏi CÙNG câu hỏi ngay sau đó -> KHÔNG trúng cache Full, chỉ được xem Public!
        var expiredReply = await service.SendMessageAsync(expiredMember.Id, UserRole.Member, question);
        Assert.Equal(AiComplianceConstants.ChatTierPublic, expiredReply.Tier);
        Assert.Equal("Kho công khai", expiredReply.TierLabel);
        Assert.False(expiredReply.FromCache);
        Assert.DoesNotContain("120 phút", expiredReply.AssistantMessage.Content);
        Assert.DoesNotContain("3 giờ", expiredReply.AssistantMessage.Content);
        Assert.Empty(expiredReply.MatchedDocTitles); // Tiêu đề Internal giả mạo bị lọc sạch!
        Assert.Equal(2, chatClient.CapturedRequests.Count);
        Assert.Equal(6, chatClient.CapturedRequests[1].AllowedDocs.Count);
        Assert.DoesNotContain(chatClient.CapturedRequests[1].AllowedDocs, d => d.Code.StartsWith("INT_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MedicalRefusal_ReturnsRefusalWithoutCallingAiClient()
    {
        await using var db = CreateDbContext();
        await KnowledgeCatalogSeeder.SeedAsync(db);

        var member = await SeedUserAsync(db, "member@smartfit.local");
        var gate = new FakeSubscriptionGateService(new Dictionary<Guid, SubscriptionStatus>
        {
            [member.Id] = SubscriptionStatus.Active
        });

        var chatClient = new FakeAiChatClient(_ =>
            throw new InvalidOperationException("Không được gọi AI client khi câu hỏi y khoa bị từ chối."));

        var (service, _, _) = CreateServices(db, gate, chatClient);

        const string rawQuestion = "kê đơn thuốc giảm đau khớp 0909123456";
        var reply = await service.SendMessageAsync(member.Id, UserRole.Member, rawQuestion);

        Assert.True(reply.AssistantMessage.IsMedicalRefusal);
        Assert.False(reply.AssistantMessage.IsFallback);
        Assert.Empty(reply.MatchedDocTitles);
        Assert.Empty(chatClient.CapturedRequests);
        Assert.Equal(AiComplianceConstants.MedicalDisclaimerVi, reply.DisclaimerVi);
        Assert.Equal(AiComplianceConstants.AiDisclosureVi, reply.AiDisclosureVi);
        Assert.Equal(AiComplianceConstants.EscalationHintVi, reply.EscalationHintVi);

        // Xác nhận event_logs không lưu nội dung câu hỏi/SĐT thô (0% PII).
        var auditLog = await db.EventLogs.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Action == "ai_chat.message_sent");
        Assert.NotNull(auditLog);
        Assert.DoesNotContain("0909123456", auditLog.MetadataJson);
        Assert.DoesNotContain("giảm đau", auditLog.MetadataJson);
    }

    [Fact]
    public async Task CursorPagination_BeforeId_Over45Messages_ReturnsExactPages()
    {
        await using var db = CreateDbContext();
        var member = await SeedUserAsync(db, "cursor@smartfit.local");
        var baseTime = new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

        for (long i = 1; i <= 45; i++)
        {
            db.AiChatMessages.Add(new AiChatMessage
            {
                Id = i,
                UserId = member.Id,
                Sender = i % 2 == 1 ? AiChatSender.User : AiChatSender.Assistant,
                Content = $"Tin nhắn số {i}",
                IsFallback = false,
                IsMedicalRefusal = false,
                VisibilityTier = AiComplianceConstants.ChatTierFull,
                CreatedAt = baseTime.AddSeconds(i)
            });
        }
        await db.SaveChangesAsync();

        var gate = new FakeSubscriptionGateService(new Dictionary<Guid, SubscriptionStatus>
        {
            [member.Id] = SubscriptionStatus.Active
        });
        var chatClient = new FakeAiChatClient(_ => throw new NotSupportedException());
        var (service, _, _) = CreateServices(db, gate, chatClient);

        // Page 1: IDs 26..45
        var page1 = await service.GetMessagesAsync(member.Id, UserRole.Member, beforeId: null, limit: 20);
        Assert.True(page1.HasMore);
        Assert.Equal(26L, page1.NextBeforeId);
        Assert.Equal(Enumerable.Range(26, 20).Select(x => (long)x), page1.Items.Select(x => x.Id));

        // Page 2: IDs 6..25
        var page2 = await service.GetMessagesAsync(member.Id, UserRole.Member, beforeId: page1.NextBeforeId, limit: 20);
        Assert.True(page2.HasMore);
        Assert.Equal(6L, page2.NextBeforeId);
        Assert.Equal(Enumerable.Range(6, 20).Select(x => (long)x), page2.Items.Select(x => x.Id));

        // Page 3: IDs 1..5
        var page3 = await service.GetMessagesAsync(member.Id, UserRole.Member, beforeId: page2.NextBeforeId, limit: 20);
        Assert.False(page3.HasMore);
        Assert.Equal(Enumerable.Range(1, 5).Select(x => (long)x), page3.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task BurstRateLimit_BlocksAfter15InMinute_AndAllowsMoreThan20AcrossWindows()
    {
        await using var db = CreateDbContext();
        await KnowledgeCatalogSeeder.SeedAsync(db);

        var member = await SeedUserAsync(db, "ratelimit@smartfit.local");
        var gate = new FakeSubscriptionGateService(new Dictionary<Guid, SubscriptionStatus>
        {
            [member.Id] = SubscriptionStatus.None
        });
        var chatClient = new FakeAiChatClient(_ =>
            Task.FromResult(new AiChatClientResult(
                Success: true,
                StatusCode: 200,
                Payload: new AiChatRawPayload("Phòng tập mở cửa 05:00–22:00.", ["Giờ mở cửa phòng tập"], false, false),
                Error: null)));

        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero));
        var (service, _, _) = CreateServices(db, gate, chatClient, clock);

        for (var i = 1; i <= 15; i++)
        {
            await service.SendMessageAsync(member.Id, UserRole.Member, $"Giờ mở cửa phòng tập câu {i}");
        }

        // Lần thứ 16 trong cùng 1 phút -> bị chặn 429 CHAT_RATE_LIMITED
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.SendMessageAsync(member.Id, UserRole.Member, "Giờ mở cửa phòng tập câu 16"));
        Assert.Equal(429, ex.StatusCode);
        Assert.Equal("CHAT_RATE_LIMITED", ex.Code);

        // Chuyển sang cửa sổ phút tiếp theo -> gửi tiếp 10 tin (tổng 25 tin/ngày > 20) vẫn thành công!
        clock.Advance(TimeSpan.FromSeconds(61));
        for (var i = 16; i <= 25; i++)
        {
            var reply = await service.SendMessageAsync(member.Id, UserRole.Member, $"Giờ mở cửa phòng tập câu {i}");
            Assert.NotNull(reply.AssistantMessage);
        }

        Assert.Equal(50, await db.AiChatMessages.CountAsync(m => m.UserId == member.Id));
    }

    [Fact]
    public async Task LocalKeywordFallback_ActivatesWhenAiClientThrows()
    {
        await using var db = CreateDbContext();
        await KnowledgeCatalogSeeder.SeedAsync(db);

        var member = await SeedUserAsync(db, "fallback@smartfit.local");
        var gate = new FakeSubscriptionGateService(new Dictionary<Guid, SubscriptionStatus>
        {
            [member.Id] = SubscriptionStatus.Expired
        });
        var chatClient = new FakeAiChatClient(_ =>
            throw new HttpRequestException("ai-service unreachable"));

        var (service, _, _) = CreateServices(db, gate, chatClient);

        var reply = await service.SendMessageAsync(
            member.Id,
            UserRole.Member,
            "Phòng tập mở cửa mấy giờ?");

        Assert.True(reply.AssistantMessage.IsFallback);
        Assert.False(reply.AssistantMessage.IsMedicalRefusal);
        Assert.Contains("05:00", reply.AssistantMessage.Content);
        Assert.Contains("22:00", reply.AssistantMessage.Content);
        Assert.Contains("Giờ mở cửa phòng tập", reply.MatchedDocTitles);
        Assert.Equal(AiComplianceConstants.ChatTierPublic, reply.Tier);
    }

    [Fact]
    public async Task KeyPoolFailover_RetriesOn429_AndSucceedsWithSecondKey()
    {
        await using var db = CreateDbContext();
        await KnowledgeCatalogSeeder.SeedAsync(db);

        var member = await SeedUserAsync(db, "failover@smartfit.local");
        var admin = await SeedUserAsync(db, "admin@smartfit.local", UserRole.Admin);

        var gate = new FakeSubscriptionGateService(new Dictionary<Guid, SubscriptionStatus>
        {
            [member.Id] = SubscriptionStatus.Active
        });

        var callCount = 0;
        var chatClient = new FakeAiChatClient(_ =>
        {
            callCount++;
            if (callCount == 1)
            {
                return Task.FromResult(new AiChatClientResult(false, 429, null, "Rate limited"));
            }

            return Task.FromResult(new AiChatClientResult(
                true,
                200,
                new AiChatRawPayload(
                    "Phòng tập mở cửa 05:00 đến 22:00 hằng ngày.",
                    ["Giờ mở cửa phòng tập"],
                    IsFallback: false,
                    IsMedicalRefusal: false),
                null));
        });

        var (service, keyPool, _) = CreateServices(db, gate, chatClient);
        var key1 = await keyPool.AddKeyAsync("gemini", "Key 1", "AIzaSyFailoverKeyOne111111", admin.Id);
        await keyPool.AddKeyAsync("gemini", "Key 2", "AIzaSyFailoverKeyTwo222222", admin.Id);

        var reply = await service.SendMessageAsync(member.Id, UserRole.Member, "Giờ mở cửa phòng tập?");

        Assert.Equal(2, callCount);
        Assert.False(reply.AssistantMessage.IsFallback);
        Assert.Contains("05:00", reply.AssistantMessage.Content);

        var persistedKey1 = await db.AiApiKeys.AsNoTracking().FirstAsync(k => k.Id == key1.Id);
        Assert.Equal(AiKeyStatus.CoolingDown, persistedKey1.Status);
    }

    [Fact]
    public async Task AdminKnowledgeDoc_CreateAndDuplicateCodeCheck()
    {
        await using var db = CreateDbContext();
        var admin = await SeedUserAsync(db, "admin-docs@smartfit.local", UserRole.Admin);
        var gate = new FakeSubscriptionGateService([]);
        var chatClient = new FakeAiChatClient(_ => throw new NotSupportedException());
        var (service, _, _) = CreateServices(db, gate, chatClient);

        var created = await service.CreateDocAsync(
            new CreateKnowledgeDocRequest(
                Code: "pub_parking_info",
                Title: "Thông tin gửi xe",
                ContentChunk: "Bãi giữ xe miễn phí cho hội viên trong 3 giờ đầu.",
                Visibility: "Public",
                Tags: ["gửi xe", "bãi xe"]),
            admin.Id);

        Assert.Equal("PUB_PARKING_INFO", created.Code);
        Assert.Equal("Public", created.Visibility);

        var dupEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.CreateDocAsync(
                new CreateKnowledgeDocRequest(
                    Code: "PUB_PARKING_INFO",
                    Title: "Trùng mã",
                    ContentChunk: "Nội dung trùng",
                    Visibility: "Public"),
                admin.Id));
        Assert.Equal(409, dupEx.StatusCode);

        var allDocs = await service.ListDocsAsync();
        Assert.Single(allDocs);
    }
}
