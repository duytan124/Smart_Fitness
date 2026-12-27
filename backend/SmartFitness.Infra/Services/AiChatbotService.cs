using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed partial class AiChatbotService(
    SmartFitnessDbContext dbContext,
    ISubscriptionGateService subscriptionGateService,
    IAiKeyPoolService keyPoolService,
    IAiChatClient chatClient,
    AiKeyPoolOptions keyPoolOptions,
    IMemoryCache memoryCache,
    IEventLogService eventLogService,
    TimeProvider? timeProvider = null) : IAiChatbotService
{
    private const int MaxMessageLength = 4000;
    private const int TopKDocs = 3;

    private const string MedicalRefusalMessageVi =
        "Mình là trợ lý AI của Smart Fitness nên không thể chẩn đoán bệnh, kê đơn hay tư vấn dùng thuốc. " +
        "Nếu bạn đang đau nhức, chấn thương hoặc có vấn đề sức khỏe, vui lòng thăm khám bác sĩ chuyên khoa " +
        "hoặc trao đổi trực tiếp với Huấn luyện viên (PT) để được hỗ trợ an toàn.";

    private const string NoDocMatchMessageVi =
        "Hiện tại mình chưa tìm thấy thông tin phù hợp trong phạm vi gói hiện tại của bạn. " +
        "Bạn vui lòng liên hệ quầy Lễ tân hoặc Huấn luyện viên (PT) để được hỗ trợ chính xác nhé.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    private static readonly HashSet<string> Stopwords = new(StringComparer.Ordinal)
    {
        "la", "va", "co", "cua", "cho", "toi", "ban", "minh", "em", "anh", "chi",
        "voi", "nhu", "nay", "kia", "nao", "sao", "duoc", "khong", "trong", "khi",
        "thi", "bi", "de", "cac", "mot", "nhung", "ve", "tu", "den", "hay", "hoac",
        "neu", "ma", "roi", "da", "se", "dang", "rat", "lam", "gi", "ai", "tai",
        "vi", "qua", "nua", "nhieu", "nha", "nhe", "a", "oi", "vui", "long", "xin",
        "hoi", "biet", "can", "phai", "muon", "du", "the",
        "is", "are", "am", "be", "to", "of", "in", "on", "at", "for", "and", "or",
        "an", "how", "what", "when", "where", "can", "my", "me", "i", "do",
        "does", "you", "your", "with", "it", "this", "that"
    };

    [GeneratedRegex(
        @"\b(?:ke don|don thuoc|chan doan|uong thuoc|thuoc giam dau|lieu thuoc|khang sinh|tiem thuoc|tri benh|prescribe|diagnose|medication|antibiotic|painkiller|dosage)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MedicalRefusalRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"[a-z0-9]+")]
    private static partial Regex TokenRegex();

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9_\-]{1,63}$")]
    private static partial Regex DocCodeRegex();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex PiiEmailRegex();

    [GeneratedRegex(@"(?<!\d)(?:\+84|84|0)(?:[\s.\-]?\d){8,10}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex PiiPhoneRegex();

    [GeneratedRegex(@"(?<!\d)\d{9,12}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex PiiNationalIdRegex();

    private sealed record CachedChatAnswer(
        string Answer,
        IReadOnlyList<string> MatchedDocTitles,
        bool IsFallback,
        bool IsMedicalRefusal);

    private DateTimeOffset UtcNow => timeProvider?.GetUtcNow() ?? VietnamTime.NowUtc;

    public async Task<AiChatReplyDto> SendMessageAsync(
        Guid userId,
        UserRole actorRole,
        string question,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var trimmedQuestion = (question ?? string.Empty).Trim();
        if (trimmedQuestion.Length == 0)
        {
            throw new DomainException(
                "INVALID_CHAT_QUESTION",
                "Vui lòng nhập câu hỏi trước khi gửi.",
                400);
        }

        if (trimmedQuestion.Length > AiComplianceConstants.ChatMaxQuestionLength)
        {
            throw new DomainException(
                "INVALID_CHAT_QUESTION",
                $"Câu hỏi không được vượt quá {AiComplianceConstants.ChatMaxQuestionLength} ký tự.",
                400);
        }

        var nowUtc = UtcNow;
        EnforceBurstRateLimit(userId, nowUtc);

        var tier = await ResolveTierAsync(userId, actorRole, ct);
        var tierLabel = ChatLabels.TierToVietnameseLabel(tier);

        var allowedDocs = await LoadAllowedDocsAsync(tier, ct);
        var allowedTitleSet = allowedDocs
            .Select(d => d.Title)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        string answer;
        IReadOnlyList<string> matchedTitles;
        bool isFallback;
        bool isMedicalRefusal;
        bool fromCache = false;

        var normalizedQuestion = NormalizeVietnamese(trimmedQuestion);
        var cacheKey = BuildFaqCacheKey(tier, BuildCacheNormalizedKey(normalizedQuestion));

        // Ưu tiên 1: Từ chối y khoa ngay tại tầng dịch vụ (không gọi LLM, không cache).
        if (IsMedicalRefusal(normalizedQuestion))
        {
            answer = MedicalRefusalMessageVi;
            matchedTitles = [];
            isFallback = false;
            isMedicalRefusal = true;
        }
        else if (memoryCache.TryGetValue<CachedChatAnswer>(cacheKey, out var cached) && cached is not null)
        {
            answer = cached.Answer;
            matchedTitles = cached.MatchedDocTitles
                .Where(t => allowedTitleSet.Contains(t))
                .ToList();
            isFallback = cached.IsFallback;
            isMedicalRefusal = cached.IsMedicalRefusal;
            fromCache = true;
        }
        else
        {
            var resolved = await AskWithFailoverOrFallbackAsync(
                trimmedQuestion,
                allowedDocs,
                allowedTitleSet,
                nowUtc,
                ct);

            answer = resolved.Answer;
            matchedTitles = resolved.MatchedDocTitles;
            isFallback = resolved.IsFallback;
            isMedicalRefusal = resolved.IsMedicalRefusal;

            // Chỉ lưu FAQ cache theo đúng phân vùng tầng gói; không cache lỗi tạm thời hoặc từ chối y khoa.
            if (resolved.ShouldCache && !isMedicalRefusal)
            {
                memoryCache.Set(
                    cacheKey,
                    new CachedChatAnswer(answer, matchedTitles, isFallback, isMedicalRefusal),
                    new MemoryCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(AiComplianceConstants.ChatFaqCacheTtlMinutes)
                    });
            }
        }

        var userMessage = new AiChatMessage
        {
            UserId = userId,
            Sender = AiChatSender.User,
            Content = Truncate(trimmedQuestion, MaxMessageLength),
            IsFallback = false,
            IsMedicalRefusal = false,
            VisibilityTier = tier,
            CreatedAt = nowUtc
        };

        var assistantMessage = new AiChatMessage
        {
            UserId = userId,
            Sender = AiChatSender.Assistant,
            Content = Truncate(answer, MaxMessageLength),
            IsFallback = isFallback,
            IsMedicalRefusal = isMedicalRefusal,
            VisibilityTier = tier,
            CreatedAt = nowUtc.AddMilliseconds(1)
        };

        dbContext.AiChatMessages.Add(userMessage);
        dbContext.AiChatMessages.Add(assistantMessage);
        await dbContext.SaveChangesAsync(ct);

        // Tuyệt đối không ghi nội dung câu hỏi/PII thô vào event_logs.
        await eventLogService.LogAsync(
            actorId: userId,
            actorRole: actorRole.ToString(),
            action: "ai_chat.message_sent",
            entity: "ai_chat_messages",
            entityId: assistantMessage.Id.ToString(CultureInfo.InvariantCulture),
            metadata: new
            {
                tier,
                isFallback,
                isMedicalRefusal,
                fromCache,
                matchedDocCount = matchedTitles.Count
            },
            ipAddress: ipAddress,
            ct: ct);

        return new AiChatReplyDto(
            UserMessage: MapMessageDto(userMessage),
            AssistantMessage: MapMessageDto(assistantMessage),
            Tier: tier,
            TierLabel: tierLabel,
            DisclaimerVi: AiComplianceConstants.MedicalDisclaimerVi,
            AiDisclosureVi: AiComplianceConstants.AiDisclosureVi,
            EscalationHintVi: AiComplianceConstants.EscalationHintVi,
            MatchedDocTitles: matchedTitles,
            FromCache: fromCache);
    }

    public async Task<AiChatHistoryDto> GetMessagesAsync(
        Guid userId,
        UserRole actorRole,
        long? beforeId,
        int limit = AiComplianceConstants.ChatDefaultPageSize,
        CancellationToken ct = default)
    {
        var clampedLimit = Math.Clamp(limit, 1, AiComplianceConstants.ChatMaxPageSize);
        var tier = await ResolveTierAsync(userId, actorRole, ct);

        var query = dbContext.AiChatMessages
            .AsNoTracking()
            .Where(m => m.UserId == userId);

        if (beforeId.HasValue)
        {
            query = query.Where(m => m.Id < beforeId.Value);
        }

        var rows = await query
            .OrderByDescending(m => m.Id)
            .Take(clampedLimit + 1)
            .ToListAsync(ct);

        var hasMore = rows.Count > clampedLimit;
        var items = rows
            .Take(clampedLimit)
            .Reverse()
            .Select(MapMessageDto)
            .ToList();

        var nextBeforeId = items.FirstOrDefault()?.Id;

        return new AiChatHistoryDto(
            Items: items,
            HasMore: hasMore,
            NextBeforeId: nextBeforeId,
            Tier: tier,
            TierLabel: ChatLabels.TierToVietnameseLabel(tier));
    }

    public async Task<IReadOnlyList<KnowledgeDocDto>> ListDocsAsync(CancellationToken ct = default)
    {
        var docs = await dbContext.KnowledgeDocs
            .AsNoTracking()
            .OrderBy(d => d.Visibility)
            .ThenBy(d => d.Code)
            .ToListAsync(ct);

        return docs.Select(MapDocDto).ToList();
    }

    public async Task<KnowledgeDocDto> CreateDocAsync(
        CreateKnowledgeDocRequest request,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (!DocCodeRegex().IsMatch(code))
        {
            throw new DomainException(
                "INVALID_KNOWLEDGE_CODE",
                "Mã tài liệu phải viết hoa, dài 2–64 ký tự và chỉ gồm chữ cái, số, dấu gạch dưới hoặc gạch ngang.",
                400);
        }

        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length is 0 or > 200)
        {
            throw new DomainException(
                "INVALID_KNOWLEDGE_TITLE",
                "Tiêu đề tài liệu phải từ 1 đến 200 ký tự.",
                400);
        }

        var contentChunk = (request.ContentChunk ?? string.Empty).Trim();
        if (contentChunk.Length is 0 or > 3000)
        {
            throw new DomainException(
                "INVALID_KNOWLEDGE_CONTENT",
                "Nội dung tài liệu phải từ 1 đến 3000 ký tự.",
                400);
        }

        if (!ChatLabels.TryParseVisibility(request.Visibility, out var visibility))
        {
            throw new DomainException(
                "INVALID_KNOWLEDGE_VISIBILITY",
                "Phạm vi hiển thị tài liệu chỉ được phép là Public hoặc Internal.",
                400);
        }

        var exists = await dbContext.KnowledgeDocs
            .AsNoTracking()
            .AnyAsync(d => d.Code == code, ct);
        if (exists)
        {
            throw new DomainException(
                "DUPLICATE_KNOWLEDGE_CODE",
                $"Mã tài liệu \"{code}\" đã tồn tại trong kho tri thức.",
                409);
        }

        var cleanTags = (request.Tags ?? [])
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToList();

        var nowUtc = UtcNow;
        var entity = new KnowledgeDoc
        {
            Id = Guid.NewGuid(),
            Code = code,
            Title = title,
            ContentChunk = contentChunk,
            Visibility = visibility,
            TagsJson = JsonSerializer.Serialize(cleanTags, JsonOptions),
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.KnowledgeDocs.Add(entity);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: UserRole.Admin.ToString(),
            action: "knowledge_doc.created",
            entity: "knowledge_docs",
            entityId: entity.Id.ToString(),
            metadata: new
            {
                entity.Code,
                visibility = entity.Visibility.ToString(),
                tagCount = cleanTags.Count
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapDocDto(entity);
    }

    public static string BuildFaqCacheKey(string tier, string normalizedQuestion) =>
        $"faq:{tier}:{normalizedQuestion}";

    public static string NormalizeVietnamese(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var replaced = text.Replace('đ', 'd').Replace('Đ', 'D');
        var decomposed = replaced.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }

        return WhitespaceRegex().Replace(builder.ToString(), " ").Trim();
    }

    public static string RedactPii(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        var redacted = PiiEmailRegex().Replace(text, "[EMAIL_REDACTED]");
        redacted = PiiPhoneRegex().Replace(redacted, "[PHONE_REDACTED]");
        redacted = PiiNationalIdRegex().Replace(redacted, "[ID_REDACTED]");
        return redacted;
    }

    private static string BuildCacheNormalizedKey(string normalizedQuestion)
    {
        var tokens = TokenRegex()
            .Matches(normalizedQuestion)
            .Select(m => m.Value)
            .ToList();
        return tokens.Count > 0 ? string.Join(' ', tokens) : normalizedQuestion;
    }

    private static bool IsMedicalRefusal(string normalizedQuestion) =>
        !string.IsNullOrEmpty(normalizedQuestion) && MedicalRefusalRegex().IsMatch(normalizedQuestion);

    private void EnforceBurstRateLimit(Guid userId, DateTimeOffset nowUtc)
    {
        var cacheKey = $"chat:rl:{userId}";
        var window = TimeSpan.FromSeconds(AiComplianceConstants.ChatBurstRateLimitWindowSeconds);
        var timestamps = memoryCache.GetOrCreate(cacheKey, entry =>
        {
            entry.SlidingExpiration = TimeSpan.FromMinutes(2);
            return new List<DateTimeOffset>();
        })!;

        lock (timestamps)
        {
            var cutoff = nowUtc - window;
            timestamps.RemoveAll(ts => ts <= cutoff);

            if (timestamps.Count >= AiComplianceConstants.ChatBurstRateLimitMaxMessages)
            {
                throw new DomainException(
                    "CHAT_RATE_LIMITED",
                    $"Bạn đã gửi tin nhắn quá nhanh (tối đa {AiComplianceConstants.ChatBurstRateLimitMaxMessages} tin nhắn trong {AiComplianceConstants.ChatBurstRateLimitWindowSeconds} giây). Vui lòng chờ một lát rồi thử lại.",
                    429);
            }

            timestamps.Add(nowUtc);
        }
    }

    private async Task<string> ResolveTierAsync(Guid userId, UserRole actorRole, CancellationToken ct)
    {
        if (actorRole != UserRole.Member)
        {
            return AiComplianceConstants.ChatTierFull;
        }

        var status = await subscriptionGateService.GetMemberStatusAsync(userId, ct);
        return status == SubscriptionStatus.Active
            ? AiComplianceConstants.ChatTierFull
            : AiComplianceConstants.ChatTierPublic;
    }

    private async Task<List<KnowledgeDoc>> LoadAllowedDocsAsync(string tier, CancellationToken ct)
    {
        var query = dbContext.KnowledgeDocs
            .AsNoTracking()
            .Where(d => d.IsActive);

        if (!string.Equals(tier, AiComplianceConstants.ChatTierFull, StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(d => d.Visibility == KnowledgeVisibility.Public);
        }

        return await query
            .OrderBy(d => d.Code)
            .ToListAsync(ct);
    }

    private async Task<(string Answer, IReadOnlyList<string> MatchedDocTitles, bool IsFallback, bool IsMedicalRefusal, bool ShouldCache)>
        AskWithFailoverOrFallbackAsync(
            string question,
            IReadOnlyList<KnowledgeDoc> allowedDocs,
            HashSet<string> allowedTitleSet,
            DateTimeOffset nowUtc,
            CancellationToken ct)
    {
        var geminiModel = string.IsNullOrWhiteSpace(keyPoolOptions.GeminiModel)
            ? AiComplianceConstants.DefaultGeminiModel
            : keyPoolOptions.GeminiModel.Trim();

        var wireDocs = allowedDocs
            .Select(d => new AiChatRagDocWire(
                Code: d.Code,
                Title: d.Title,
                ContentChunk: d.ContentChunk,
                Tags: ParseTags(d.TagsJson)))
            .ToList();

        var triedKeyIds = new HashSet<Guid>();
        var hadAnyKey = false;

        for (var attempt = 0; attempt < AiComplianceConstants.MaxAiAttempts; attempt++)
        {
            var acquiredKey = await keyPoolService.AcquireNextKeyAsync(
                AiComplianceConstants.DefaultGeminiProvider,
                nowUtc,
                ct);

            if (acquiredKey is not null)
            {
                if (!triedKeyIds.Add(acquiredKey.Id))
                {
                    break;
                }

                hadAnyKey = true;
            }
            else if (attempt > 0)
            {
                break;
            }

            var proxyRequest = new AiChatProxyRequest(
                Question: RedactPii(question),
                AllowedDocs: wireDocs,
                GeminiApiKey: acquiredKey?.DecryptedApiKey,
                GeminiModel: geminiModel);

            AiChatClientResult result;
            try
            {
                result = await chatClient.AskAsync(proxyRequest, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                if (acquiredKey is not null)
                {
                    await keyPoolService.ReportFailureAsync(acquiredKey.Id, isRateLimitOrUnavailable: true, ct);
                }

                break;
            }

            if (result.Success && result.Payload is not null && !string.IsNullOrWhiteSpace(result.Payload.Answer))
            {
                if (acquiredKey is not null)
                {
                    await keyPoolService.ReportSuccessAsync(acquiredKey.Id, ct);
                }

                var safeTitles = result.Payload.MatchedDocTitles
                    .Where(t => allowedTitleSet.Contains(t))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var shouldCache = !result.Payload.IsMedicalRefusal
                    && (!result.Payload.IsFallback || !hadAnyKey);

                return (
                    Answer: result.Payload.Answer.Trim(),
                    MatchedDocTitles: safeTitles,
                    IsFallback: result.Payload.IsFallback,
                    IsMedicalRefusal: result.Payload.IsMedicalRefusal,
                    ShouldCache: shouldCache);
            }

            var isRateLimitOrUnavailable = result.StatusCode is 429 or 503;
            if (acquiredKey is not null)
            {
                await keyPoolService.ReportFailureAsync(acquiredKey.Id, isRateLimitOrUnavailable, ct);
            }

            if (!hadAnyKey || !isRateLimitOrUnavailable)
            {
                break;
            }
        }

        var localFallback = BuildLocalFallback(question, allowedDocs);
        return (
            Answer: localFallback.Answer,
            MatchedDocTitles: localFallback.MatchedDocTitles,
            IsFallback: true,
            IsMedicalRefusal: false,
            ShouldCache: false);
    }

    private static (string Answer, IReadOnlyList<string> MatchedDocTitles) BuildLocalFallback(
        string question,
        IReadOnlyList<KnowledgeDoc> allowedDocs)
    {
        var topDocs = RetrieveTopDocsLocal(question, allowedDocs, TopKDocs);
        if (topDocs.Count == 0)
        {
            return (NoDocMatchMessageVi, []);
        }

        var matchedTitles = topDocs.Select(d => d.Title).ToList();
        if (topDocs.Count == 1)
        {
            var doc = topDocs[0];
            return ($"Theo tài liệu \"{doc.Title}\": {doc.ContentChunk.Trim()}", matchedTitles);
        }

        var builder = new StringBuilder("Thông tin phù hợp từ tài liệu phòng tập:");
        foreach (var doc in topDocs)
        {
            builder.Append('\n')
                .Append("- ")
                .Append(doc.Title)
                .Append(": ")
                .Append(doc.ContentChunk.Trim());
        }

        return (builder.ToString(), matchedTitles);
    }

    private static List<KnowledgeDoc> RetrieveTopDocsLocal(
        string question,
        IReadOnlyList<KnowledgeDoc> allowedDocs,
        int topK)
    {
        if (allowedDocs.Count == 0)
        {
            return [];
        }

        var qNorm = NormalizeVietnamese(question);
        var qTokenList = TokenizeNormalized(qNorm, removeStopwords: true);
        if (qTokenList.Count == 0)
        {
            qTokenList = TokenizeNormalized(qNorm, removeStopwords: false);
        }

        if (qTokenList.Count == 0)
        {
            return [];
        }

        var qTokens = qTokenList.ToHashSet(StringComparer.Ordinal);
        var qBigrams = new List<string>();
        for (var i = 0; i < qTokenList.Count - 1; i++)
        {
            qBigrams.Add($"{qTokenList[i]} {qTokenList[i + 1]}");
        }

        var scored = new List<(KnowledgeDoc Doc, double Score)>();
        foreach (var doc in allowedDocs)
        {
            var titleNorm = NormalizeVietnamese(doc.Title);
            var contentNorm = NormalizeVietnamese(doc.ContentChunk);
            var tagsNorm = NormalizeVietnamese(string.Join(' ', ParseTags(doc.TagsJson)));

            var titleTokens = TokenizeNormalized(titleNorm, removeStopwords: false).ToHashSet(StringComparer.Ordinal);
            var contentTokens = TokenizeNormalized(contentNorm, removeStopwords: false).ToHashSet(StringComparer.Ordinal);
            var tagsTokens = TokenizeNormalized(tagsNorm, removeStopwords: false).ToHashSet(StringComparer.Ordinal);

            var allTokens = new HashSet<string>(titleTokens, StringComparer.Ordinal);
            allTokens.UnionWith(contentTokens);
            allTokens.UnionWith(tagsTokens);

            var titleHits = qTokens.Count(titleTokens.Contains);
            var tagHits = qTokens.Count(tagsTokens.Contains);
            var contentHits = qTokens.Count(contentTokens.Contains);
            var uniqueHits = qTokens.Count(allTokens.Contains);
            var coverage = (double)uniqueHits / qTokens.Count;

            var score = 2.0 * titleHits + 1.5 * tagHits + 1.0 * contentHits;

            var fullSubstring = false;
            if (qNorm.Length >= 4)
            {
                if (titleNorm.Contains(qNorm, StringComparison.Ordinal))
                {
                    score += 6.0;
                    fullSubstring = true;
                }
                else if (tagsNorm.Contains(qNorm, StringComparison.Ordinal))
                {
                    score += 4.0;
                    fullSubstring = true;
                }
                else if (contentNorm.Contains(qNorm, StringComparison.Ordinal))
                {
                    score += 3.0;
                    fullSubstring = true;
                }
            }

            var bigramHits = 0;
            foreach (var bigram in qBigrams)
            {
                var matchedBg = false;
                if (titleNorm.Contains(bigram, StringComparison.Ordinal))
                {
                    score += 3.0;
                    matchedBg = true;
                }
                if (tagsNorm.Contains(bigram, StringComparison.Ordinal))
                {
                    score += 2.0;
                    matchedBg = true;
                }
                if (contentNorm.Contains(bigram, StringComparison.Ordinal))
                {
                    score += 1.5;
                    matchedBg = true;
                }
                if (matchedBg)
                {
                    bigramHits++;
                }
            }

            var qualifies = fullSubstring
                || bigramHits >= 1
                || (qTokens.Count == 1 && uniqueHits == 1)
                || (coverage >= 0.5 && (titleHits + tagHits) >= 1);

            if (qualifies && score > 0.0)
            {
                scored.Add((doc, score));
            }
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Doc.Code, StringComparer.Ordinal)
            .Take(Math.Max(1, topK))
            .Select(x => x.Doc)
            .ToList();
    }

    private static List<string> TokenizeNormalized(string normalizedText, bool removeStopwords)
    {
        var result = new List<string>();
        foreach (Match match in TokenRegex().Matches(normalizedText))
        {
            var token = match.Value;
            if (token.Length < 2 && !token.Any(char.IsDigit))
            {
                continue;
            }

            if (removeStopwords && Stopwords.Contains(token))
            {
                continue;
            }

            result.Add(token);
        }

        return result;
    }

    private static IReadOnlyList<string> ParseTags(string? tagsJson)
    {
        if (string.IsNullOrWhiteSpace(tagsJson))
        {
            return [];
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<List<string>>(tagsJson, JsonOptions);
            return parsed?
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim())
                .ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength];

    private static AiChatMessageDto MapMessageDto(AiChatMessage message) =>
        new(
            Id: message.Id,
            Sender: message.Sender.ToString(),
            Content: message.Content,
            IsFallback: message.IsFallback,
            IsMedicalRefusal: message.IsMedicalRefusal,
            VisibilityTier: message.VisibilityTier,
            CreatedAt: message.CreatedAt);

    private static KnowledgeDocDto MapDocDto(KnowledgeDoc doc) =>
        new(
            Id: doc.Id,
            Code: doc.Code,
            Title: doc.Title,
            ContentChunk: doc.ContentChunk,
            Visibility: doc.Visibility.ToString(),
            VisibilityLabel: doc.Visibility.ToVietnameseLabel(),
            Tags: ParseTags(doc.TagsJson),
            IsActive: doc.IsActive,
            CreatedAt: doc.CreatedAt,
            UpdatedAt: doc.UpdatedAt);
}
