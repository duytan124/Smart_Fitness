using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Chat;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.External;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class NullChatRealtimeNotifier : IChatRealtimeNotifier
{
    public Task NotifyMessageAsync(
        Guid threadId,
        DirectChatMessageDto message,
        CancellationToken ct = default) => Task.CompletedTask;

    public Task NotifyThreadReadOnlyChangedAsync(
        Guid threadId,
        bool isReadOnly,
        string? reason,
        CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class DirectChatService(
    SmartFitnessDbContext dbContext,
    ISubscriptionGateService subscriptionGateService,
    IChatRealtimeNotifier realtimeNotifier,
    IFileStorage fileStorage,
    IEventLogService eventLogService,
    TimeProvider? timeProvider = null) : IDirectChatService
{
    public const int MaxTextLength = 2000;
    public const int MaxImageUrlLength = 500;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;
    private const int StreamCopyBufferSize = 81920;

    public const string ReasonPtReassigned = "Đã đổi huấn luyện viên phụ trách.";
    public const string ReasonPtDepleted = "Gói PT đã sử dụng hết số buổi.";
    public const string ReasonPtExpired = "Gói PT đã hết hạn.";
    public const string ReasonMembershipFrozen = "Gói hội viên đang trong thời gian bảo lưu.";
    public const string ReasonMembershipInactive = "Gói hội viên chưa kích hoạt hoặc đã hết hạn.";

    private DateTimeOffset UtcNow => timeProvider?.GetUtcNow() ?? VietnamTime.NowUtc;

    public async Task<IReadOnlyList<DirectChatThreadDto>> ListThreadsAsync(
        Guid userId,
        UserRole role,
        CancellationToken ct = default)
    {
        IQueryable<DirectChatThread> query = dbContext.DirectChatThreads
            .Include(t => t.Member)
            .Include(t => t.Pt)
            .Include(t => t.Subscription)
                .ThenInclude(s => s!.PtPackage);

        query = role switch
        {
            UserRole.Member => query.Where(t => t.MemberId == userId),
            UserRole.PT => query.Where(t => t.PtId == userId),
            UserRole.Admin => query,
            _ => throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền xem danh sách luồng trò chuyện trực tiếp.",
                403)
        };

        var threads = await query
            .OrderByDescending(t => t.UpdatedAt)
            .ToListAsync(ct);

        if (threads.Count == 0)
        {
            return [];
        }

        var hvStatusCache = new Dictionary<Guid, SubscriptionStatus>();
        var activePtSubsCache = new Dictionary<Guid, List<Subscription>>();
        var pendingNotifications = new List<(Guid ThreadId, bool IsReadOnly, string? Reason)>();
        var hasChanges = false;
        var nowUtc = UtcNow;

        var claimedPairs = threads
            .Select(t => (t.SubscriptionId, t.PtId))
            .ToHashSet();

        foreach (var thread in threads)
        {
            if (!hvStatusCache.TryGetValue(thread.MemberId, out var hvStatus))
            {
                hvStatus = await subscriptionGateService.GetMemberStatusAsync(thread.MemberId, ct);
                hvStatusCache[thread.MemberId] = hvStatus;
            }

            var (targetReadOnly, targetReason) = EvaluateReadOnlyState(
                thread.Subscription,
                thread.PtId,
                hvStatus,
                nowUtc);

            // Chỉ tự chuyển liên kết sang gói PT mới còn hiệu lực với CÙNG PT khi gói hiện tại đã hết hạn hoặc hết buổi.
            // Tuyệt đối không tự mở khóa luồng đã bị đổi PT (ReasonPtReassigned) hoặc bị khóa do gói hội viên.
            if (targetReadOnly && targetReason is ReasonPtDepleted or ReasonPtExpired)
            {
                if (!activePtSubsCache.TryGetValue(thread.MemberId, out var memberActivePtSubs))
                {
                    memberActivePtSubs = await dbContext.Subscriptions
                        .Include(s => s.PtPackage)
                        .Where(s =>
                            s.MemberId == thread.MemberId &&
                            s.Kind == SubscriptionKind.Pt &&
                            s.AssignedPtId != null &&
                            s.Status == SubscriptionRecordStatus.Active &&
                            s.EndAt > nowUtc)
                        .OrderByDescending(s => s.EndAt)
                        .ToListAsync(ct);
                    activePtSubsCache[thread.MemberId] = memberActivePtSubs;
                }

                var replacementSub = memberActivePtSubs.FirstOrDefault(s =>
                    s.AssignedPtId == thread.PtId &&
                    (!s.TotalSessions.HasValue || (s.TotalSessions.Value - s.UsedSessions) > 0));

                if (replacementSub is not null)
                {
                    if (thread.SubscriptionId == replacementSub.Id)
                    {
                        (targetReadOnly, targetReason) = EvaluateReadOnlyState(
                            replacementSub,
                            thread.PtId,
                            hvStatus,
                            nowUtc);
                    }
                    else if (!claimedPairs.Contains((replacementSub.Id, thread.PtId)))
                    {
                        claimedPairs.Remove((thread.SubscriptionId, thread.PtId));
                        thread.SubscriptionId = replacementSub.Id;
                        thread.Subscription = replacementSub;
                        thread.UpdatedAt = nowUtc;
                        claimedPairs.Add((replacementSub.Id, thread.PtId));
                        hasChanges = true;

                        (targetReadOnly, targetReason) = EvaluateReadOnlyState(
                            replacementSub,
                            thread.PtId,
                            hvStatus,
                            nowUtc);
                    }
                }
            }

            if (ApplyReadOnlyIfChanged(thread, targetReadOnly, targetReason, nowUtc))
            {
                hasChanges = true;
                pendingNotifications.Add((thread.Id, thread.IsReadOnly, thread.ReadOnlyReason));
            }
        }

        if (hasChanges)
        {
            await dbContext.SaveChangesAsync(ct);
            foreach (var notification in pendingNotifications)
            {
                await realtimeNotifier.NotifyThreadReadOnlyChangedAsync(
                    notification.ThreadId,
                    notification.IsReadOnly,
                    notification.Reason,
                    ct);
            }
        }

        // Gộp chung 1 phiên duy nhất cho mỗi cặp (Hội viên, PT)
        var groupedPairs = threads
            .GroupBy(t => (t.MemberId, t.PtId))
            .ToList();

        var allThreadIds = threads.Select(t => t.Id).ToList();
        var latestMsgByThread = await LoadLatestMessageInfoByThreadAsync(allThreadIds, ct);

        var unifiedDtos = new List<DirectChatThreadDto>(groupedPairs.Count);
        foreach (var group in groupedPairs)
        {
            var canonical = group
                .OrderBy(t => t.IsReadOnly ? 1 : 0)
                .ThenByDescending(t => t.LastMessageAt ?? t.UpdatedAt)
                .ThenByDescending(t => t.CreatedAt)
                .First();

            (long Id, string Preview, DateTimeOffset CreatedAt)? newestMsg = null;
            foreach (var item in group)
            {
                if (latestMsgByThread.TryGetValue(item.Id, out var info))
                {
                    if (newestMsg is null || info.Id > newestMsg.Value.Id)
                    {
                        newestMsg = info;
                    }
                }
            }

            var effectiveLastMessageAt = newestMsg?.CreatedAt
                ?? group.Max(t => t.LastMessageAt);

            unifiedDtos.Add(MapThreadDto(
                canonical,
                newestMsg?.Preview,
                effectiveLastMessageAt));
        }

        return unifiedDtos
            .OrderByDescending(t => t.LastMessageAt ?? t.UpdatedAt)
            .ToList();
    }

    public async Task<DirectChatThreadDto> EnsureThreadForSubscriptionAsync(
        Guid requesterId,
        UserRole role,
        Guid? subscriptionId,
        CancellationToken ct = default)
    {
        if (role is not (UserRole.Member or UserRole.PT or UserRole.Admin))
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền mở luồng trò chuyện giữa hội viên và huấn luyện viên.",
                403);
        }

        var nowUtc = UtcNow;
        Subscription? subscription;

        if (subscriptionId.HasValue && subscriptionId.Value != Guid.Empty)
        {
            subscription = await dbContext.Subscriptions
                .Include(s => s.PtPackage)
                .FirstOrDefaultAsync(s => s.Id == subscriptionId.Value, ct)
                ?? throw new DomainException(
                    "SUBSCRIPTION_NOT_FOUND",
                    "Không tìm thấy gói PT.",
                    404);

            if (subscription.Kind != SubscriptionKind.Pt)
            {
                throw new DomainException(
                    "INVALID_SUBSCRIPTION_KIND",
                    "Chỉ gói tập PT mới hỗ trợ mở luồng trò chuyện trực tiếp với huấn luyện viên.",
                    400);
            }

            var isAllowed = role == UserRole.Admin ||
                subscription.MemberId == requesterId ||
                subscription.AssignedPtId == requesterId;

            if (!isAllowed)
            {
                throw new DomainException(
                    "FORBIDDEN",
                    "Bạn không có quyền truy cập gói PT này.",
                    403);
            }
        }
        else if (role == UserRole.Member)
        {
            var candidates = await dbContext.Subscriptions
                .Include(s => s.PtPackage)
                .Where(s =>
                    s.MemberId == requesterId &&
                    s.Kind == SubscriptionKind.Pt &&
                    s.AssignedPtId != null &&
                    s.Status == SubscriptionRecordStatus.Active &&
                    s.EndAt > nowUtc)
                .OrderByDescending(s => s.EndAt)
                .ToListAsync(ct);

            subscription = candidates.FirstOrDefault(s =>
                !s.TotalSessions.HasValue || (s.TotalSessions.Value - s.UsedSessions) > 0)
                ?? throw new DomainException(
                    "ACTIVE_PT_SUBSCRIPTION_NOT_FOUND",
                    "Bạn chưa có gói PT đang hoạt động với huấn luyện viên phụ trách.",
                    404);
        }
        else
        {
            throw new DomainException(
                "SUBSCRIPTION_ID_REQUIRED",
                "Vui lòng chọn gói PT của hội viên để mở luồng trò chuyện.",
                400);
        }

        if (!subscription.AssignedPtId.HasValue)
        {
            throw new DomainException(
                "ASSIGNED_PT_MISSING",
                "Gói PT hiện chưa được phân công huấn luyện viên phụ trách.",
                400);
        }

        var ptId = subscription.AssignedPtId.Value;

        var siblingThreads = await dbContext.DirectChatThreads
            .Include(t => t.Member)
            .Include(t => t.Pt)
            .Include(t => t.Subscription)
                .ThenInclude(s => s!.PtPackage)
            .Where(t => t.MemberId == subscription.MemberId && t.PtId == ptId)
            .OrderByDescending(t => t.LastMessageAt ?? t.UpdatedAt)
            .ThenByDescending(t => t.CreatedAt)
            .ToListAsync(ct);

        var thread = siblingThreads.FirstOrDefault(t => t.SubscriptionId == subscription.Id)
            ?? siblingThreads.FirstOrDefault(t =>
                !string.Equals(t.ReadOnlyReason, ReasonPtReassigned, StringComparison.Ordinal))
            ?? siblingThreads.FirstOrDefault();

        if (thread is null)
        {
            var hvStatus = await subscriptionGateService.GetMemberStatusAsync(subscription.MemberId, ct);
            var (initialReadOnly, initialReason) = EvaluateReadOnlyState(subscription, ptId, hvStatus, nowUtc);

            thread = new DirectChatThread
            {
                Id = Guid.NewGuid(),
                MemberId = subscription.MemberId,
                PtId = ptId,
                SubscriptionId = subscription.Id,
                IsReadOnly = initialReadOnly,
                ReadOnlyReason = initialReason,
                LastMessageAt = null,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
                Subscription = subscription
            };

            dbContext.DirectChatThreads.Add(thread);
            await dbContext.SaveChangesAsync(ct);

            thread = await dbContext.DirectChatThreads
                .Include(t => t.Member)
                .Include(t => t.Pt)
                .Include(t => t.Subscription)
                    .ThenInclude(s => s!.PtPackage)
                .FirstAsync(t => t.Id == thread.Id, ct);

            siblingThreads = [thread];
        }
        else
        {
            if (thread.SubscriptionId != subscription.Id &&
                siblingThreads.All(t => t.SubscriptionId != subscription.Id))
            {
                thread.SubscriptionId = subscription.Id;
                thread.Subscription = subscription;
                thread.UpdatedAt = nowUtc;
                await dbContext.SaveChangesAsync(ct);
            }

            await EvaluateAndSyncReadOnlyAsync(thread, ct);
        }

        var siblingIds = siblingThreads.Select(t => t.Id).ToList();
        var latestMap = await LoadLatestMessageInfoByThreadAsync(siblingIds, ct);
        var newest = latestMap.Values
            .OrderByDescending(v => v.Id)
            .FirstOrDefault();
        var hasNewest = latestMap.Count > 0;
        var effectiveLastAt = hasNewest ? newest.CreatedAt : siblingThreads.Max(t => t.LastMessageAt);

        return MapThreadDto(thread, hasNewest ? newest.Preview : null, effectiveLastAt);
    }

    public async Task<DirectChatHistoryDto> GetMessagesAsync(
        Guid userId,
        UserRole role,
        Guid threadId,
        long? beforeId,
        int limit = DefaultPageSize,
        CancellationToken ct = default)
    {
        var thread = await LoadThreadOrThrowAsync(threadId, ct);

        if (role != UserRole.Admin && thread.MemberId != userId && thread.PtId != userId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền xem luồng trò chuyện này.",
                403);
        }

        // BR-36: Luôn cho phép đọc toàn bộ lịch sử của cặp (Hội viên, PT) trong 1 phiên thống nhất.
        await EvaluateAndSyncReadOnlyAsync(thread, ct);

        var siblingThreadIds = await dbContext.DirectChatThreads
            .AsNoTracking()
            .Where(t => t.MemberId == thread.MemberId && t.PtId == thread.PtId)
            .Select(t => t.Id)
            .ToListAsync(ct);

        if (!siblingThreadIds.Contains(thread.Id))
        {
            siblingThreadIds.Add(thread.Id);
        }

        var clampedLimit = Math.Clamp(limit, 1, MaxPageSize);

        var query = dbContext.DirectChatMessages
            .AsNoTracking()
            .Include(m => m.Sender)
            .Where(m => siblingThreadIds.Contains(m.ThreadId));

        if (beforeId.HasValue)
        {
            query = query.Where(m => m.Id < beforeId.Value);
        }

        var rows = await query
            .OrderByDescending(m => m.Id)
            .Take(clampedLimit + 1)
            .ToListAsync(ct);

        var hasMore = rows.Count > clampedLimit;
        var selectedRows = rows
            .Take(clampedLimit)
            .Reverse()
            .ToList();

        var items = new List<DirectChatMessageDto>(selectedRows.Count);
        foreach (var row in selectedRows)
        {
            items.Add(await MapMessageDtoAsync(row, thread, ct));
        }

        var nextBeforeId = hasMore ? items.FirstOrDefault()?.Id : null;
        var latestMap = await LoadLatestMessageInfoByThreadAsync(siblingThreadIds, ct);
        var newest = latestMap.Values.OrderByDescending(v => v.Id).FirstOrDefault();
        var hasNewest = latestMap.Count > 0;
        var effectiveLastAt = hasNewest ? newest.CreatedAt : thread.LastMessageAt;

        return new DirectChatHistoryDto(
            Thread: MapThreadDto(thread, hasNewest ? newest.Preview : null, effectiveLastAt),
            Items: items,
            HasMore: hasMore,
            NextBeforeId: nextBeforeId);
    }

    public async Task<DirectChatMessageDto> SendMessageAsync(
        Guid senderId,
        UserRole role,
        Guid threadId,
        string? text,
        string? imageUrl,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var thread = await LoadThreadOrThrowAsync(threadId, ct);

        EnsureWriteParticipant(thread, senderId);

        var trimmedText = NormalizeOptionalText(text);
        var trimmedImageUrl = NormalizeOptionalImageUrl(imageUrl);

        if (trimmedText is null && trimmedImageUrl is null)
        {
            throw new DomainException(
                "EMPTY_CHAT_MESSAGE",
                "Vui lòng nhập nội dung tin nhắn hoặc đính kèm hình ảnh.",
                400);
        }

        await EvaluateAndSyncReadOnlyAsync(thread, ct);
        if (thread.IsReadOnly)
        {
            throw new DomainException(
                "CHAT_READ_ONLY",
                thread.ReadOnlyReason ?? "Luồng trò chuyện hiện đang ở chế độ chỉ đọc.",
                403);
        }

        var nowUtc = UtcNow;
        var message = new DirectChatMessage
        {
            ThreadId = thread.Id,
            SenderId = senderId,
            Text = trimmedText,
            ImageUrl = trimmedImageUrl,
            CreatedAt = nowUtc
        };

        dbContext.DirectChatMessages.Add(message);
        thread.LastMessageAt = nowUtc;
        thread.UpdatedAt = nowUtc;
        await dbContext.SaveChangesAsync(ct);

        var dto = await MapMessageDtoAsync(message, thread, senderId, role, ct);

        await realtimeNotifier.NotifyMessageAsync(thread.Id, dto, ct);

        // Tuyệt đối không ghi nội dung tin nhắn hoặc PII thô vào event_logs.
        await eventLogService.LogAsync(
            actorId: senderId,
            actorRole: role.ToString(),
            action: "direct_chat.message_sent",
            entity: "direct_chat_messages",
            entityId: message.Id.ToString(CultureInfo.InvariantCulture),
            metadata: new
            {
                threadId = thread.Id,
                hasText = trimmedText is not null,
                hasImage = trimmedImageUrl is not null
            },
            ipAddress: ipAddress,
            ct: ct);

        return dto;
    }

    public async Task<DirectChatMessageDto> UploadImageMessageAsync(
        Guid senderId,
        UserRole role,
        Guid threadId,
        string fileName,
        long fileSize,
        Stream content,
        string? caption = null,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var thread = await LoadThreadOrThrowAsync(threadId, ct);

        // Kiểm tra quyền tham gia và trạng thái chỉ đọc TRƯỚC khi đọc/lưu trữ dữ liệu ảnh.
        EnsureWriteParticipant(thread, senderId);

        await EvaluateAndSyncReadOnlyAsync(thread, ct);
        if (thread.IsReadOnly)
        {
            throw new DomainException(
                "CHAT_READ_ONLY",
                thread.ReadOnlyReason ?? "Luồng trò chuyện hiện đang ở chế độ chỉ đọc.",
                403);
        }

        var trimmedCaption = NormalizeOptionalText(caption);

        if (fileSize <= 0)
        {
            throw new DomainException(
                "INVALID_IMAGE_FILE",
                "Tệp hình ảnh tải lên bị rỗng hoặc không hợp lệ.",
                400);
        }

        if (fileSize > MediaUploadValidator.MaxChatImageBytes)
        {
            throw new DomainException(
                "FILE_TOO_LARGE",
                "Dung lượng hình ảnh vượt quá giới hạn cho phép (tối đa 5 MB).",
                413);
        }

        await using var buffer = new MemoryStream((int)Math.Min(fileSize, 512 * 1024));
        var chunk = new byte[StreamCopyBufferSize];
        long totalBytesRead = 0;

        while (true)
        {
            var read = await content.ReadAsync(chunk, ct);
            if (read == 0)
            {
                break;
            }

            totalBytesRead += read;
            if (totalBytesRead > MediaUploadValidator.MaxChatImageBytes)
            {
                throw new DomainException(
                    "FILE_TOO_LARGE",
                    "Dung lượng hình ảnh vượt quá giới hạn cho phép (tối đa 5 MB).",
                    413);
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }

        var headerLength = (int)Math.Min(buffer.Length, 16);
        var headerSpan = buffer.TryGetBuffer(out var segment)
            ? segment.AsSpan(0, headerLength)
            : buffer.ToArray().AsSpan(0, headerLength);

        var validated = MediaUploadValidator.ValidateChatImage(fileName, totalBytesRead, headerSpan);

        var objectKey = $"chat-images/{thread.Id:N}/{Guid.NewGuid():N}{validated.Extension}";
        buffer.Position = 0;
        var storedKey = await fileStorage.UploadAsync(objectKey, buffer, validated.ContentType, ct);

        if (string.IsNullOrWhiteSpace(storedKey) || storedKey.Length > MaxImageUrlLength)
        {
            throw new DomainException(
                "INVALID_IMAGE_URL",
                "Đường dẫn lưu trữ hình ảnh vượt quá giới hạn cho phép.",
                500);
        }

        var nowUtc = UtcNow;
        var message = new DirectChatMessage
        {
            ThreadId = thread.Id,
            SenderId = senderId,
            Text = trimmedCaption,
            // Lưu objectKey sạch để mỗi lần đọc tin nhắn đều tái ký URL tạm thời mới.
            ImageUrl = storedKey,
            CreatedAt = nowUtc
        };

        dbContext.DirectChatMessages.Add(message);
        thread.LastMessageAt = nowUtc;
        thread.UpdatedAt = nowUtc;
        await dbContext.SaveChangesAsync(ct);

        var dto = await MapMessageDtoAsync(message, thread, senderId, role, ct);

        await realtimeNotifier.NotifyMessageAsync(thread.Id, dto, ct);

        await eventLogService.LogAsync(
            actorId: senderId,
            actorRole: role.ToString(),
            action: "direct_chat.image_uploaded",
            entity: "direct_chat_messages",
            entityId: message.Id.ToString(CultureInfo.InvariantCulture),
            metadata: new
            {
                threadId = thread.Id,
                objectKey = storedKey,
                contentType = validated.ContentType,
                fileSizeBytes = totalBytesRead,
                hasCaption = trimmedCaption is not null
            },
            ipAddress: ipAddress,
            ct: ct);

        return dto;
    }

    public async Task<bool> IsThreadParticipantAsync(
        Guid userId,
        UserRole role,
        Guid threadId,
        CancellationToken ct = default)
    {
        var thread = await dbContext.DirectChatThreads
            .AsNoTracking()
            .Select(t => new { t.Id, t.MemberId, t.PtId })
            .FirstOrDefaultAsync(t => t.Id == threadId, ct);

        if (thread is null)
        {
            return false;
        }

        return role == UserRole.Admin || thread.MemberId == userId || thread.PtId == userId;
    }

    public async Task EvaluateAndSyncReadOnlyAsync(
        DirectChatThread thread,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(thread);

        var subscription = thread.Subscription ??
            await dbContext.Subscriptions
                .FirstOrDefaultAsync(s => s.Id == thread.SubscriptionId, ct);

        var hvStatus = await subscriptionGateService.GetMemberStatusAsync(thread.MemberId, ct);
        var nowUtc = UtcNow;
        var (targetReadOnly, targetReason) = EvaluateReadOnlyState(
            subscription,
            thread.PtId,
            hvStatus,
            nowUtc);

        var reLinkedSub = false;
        if (targetReadOnly && targetReason is ReasonPtDepleted or ReasonPtExpired)
        {
            var activeSamePtSubs = await dbContext.Subscriptions
                .Include(s => s.PtPackage)
                .Where(s =>
                    s.MemberId == thread.MemberId &&
                    s.Kind == SubscriptionKind.Pt &&
                    s.AssignedPtId == thread.PtId &&
                    s.Status == SubscriptionRecordStatus.Active &&
                    s.EndAt > nowUtc)
                .OrderByDescending(s => s.EndAt)
                .ToListAsync(ct);

            var activeCandidate = activeSamePtSubs.FirstOrDefault(s =>
                !s.TotalSessions.HasValue || (s.TotalSessions.Value - s.UsedSessions) > 0);

            if (activeCandidate is not null)
            {
                if (thread.SubscriptionId == activeCandidate.Id)
                {
                    (targetReadOnly, targetReason) = EvaluateReadOnlyState(
                        activeCandidate,
                        thread.PtId,
                        hvStatus,
                        nowUtc);
                }
                else
                {
                    var alreadyClaimed = await dbContext.DirectChatThreads
                        .AnyAsync(t =>
                            t.Id != thread.Id &&
                            t.SubscriptionId == activeCandidate.Id &&
                            t.PtId == thread.PtId,
                            ct);

                    if (!alreadyClaimed)
                    {
                        thread.SubscriptionId = activeCandidate.Id;
                        thread.Subscription = activeCandidate;
                        thread.UpdatedAt = nowUtc;
                        reLinkedSub = true;

                        (targetReadOnly, targetReason) = EvaluateReadOnlyState(
                            activeCandidate,
                            thread.PtId,
                            hvStatus,
                            nowUtc);
                    }
                }
            }
        }

        var changedReadOnly = ApplyReadOnlyIfChanged(thread, targetReadOnly, targetReason, nowUtc);
        if (changedReadOnly || reLinkedSub)
        {
            await dbContext.SaveChangesAsync(ct);
            if (changedReadOnly)
            {
                await realtimeNotifier.NotifyThreadReadOnlyChangedAsync(
                    thread.Id,
                    thread.IsReadOnly,
                    thread.ReadOnlyReason,
                    ct);
            }
        }
    }

    public static (bool IsReadOnly, string? Reason) EvaluateReadOnlyState(
        Subscription? subscription,
        Guid threadPtId,
        SubscriptionStatus hvMembershipStatus,
        DateTimeOffset nowUtc)
    {
        if (subscription is null || subscription.AssignedPtId != threadPtId)
        {
            return (true, ReasonPtReassigned);
        }

        if (subscription.Status == SubscriptionRecordStatus.Depleted ||
            (subscription.TotalSessions.HasValue && (subscription.TotalSessions.Value - subscription.UsedSessions) <= 0))
        {
            return (true, ReasonPtDepleted);
        }

        if (subscription.Status == SubscriptionRecordStatus.Expired || subscription.EndAt <= nowUtc)
        {
            return (true, ReasonPtExpired);
        }

        if (hvMembershipStatus == SubscriptionStatus.Frozen)
        {
            return (true, ReasonMembershipFrozen);
        }

        if (hvMembershipStatus != SubscriptionStatus.Active)
        {
            return (true, ReasonMembershipInactive);
        }

        return (false, null);
    }

    private static bool ApplyReadOnlyIfChanged(
        DirectChatThread thread,
        bool targetReadOnly,
        string? targetReason,
        DateTimeOffset nowUtc)
    {
        if (thread.IsReadOnly == targetReadOnly &&
            string.Equals(thread.ReadOnlyReason, targetReason, StringComparison.Ordinal))
        {
            return false;
        }

        thread.IsReadOnly = targetReadOnly;
        thread.ReadOnlyReason = targetReason;
        thread.UpdatedAt = nowUtc;
        return true;
    }

    private async Task<DirectChatThread> LoadThreadOrThrowAsync(Guid threadId, CancellationToken ct) =>
        await dbContext.DirectChatThreads
            .Include(t => t.Member)
            .Include(t => t.Pt)
            .Include(t => t.Subscription)
                .ThenInclude(s => s!.PtPackage)
            .FirstOrDefaultAsync(t => t.Id == threadId, ct)
        ?? throw new DomainException(
            "CHAT_THREAD_NOT_FOUND",
            "Không tìm thấy luồng trò chuyện.",
            404);

    private static void EnsureWriteParticipant(DirectChatThread thread, Guid senderId)
    {
        if (thread.MemberId != senderId && thread.PtId != senderId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Chỉ hội viên và huấn luyện viên phụ trách của luồng này mới có thể gửi tin nhắn.",
                403);
        }
    }

    private static string? NormalizeOptionalText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        if (trimmed.Length > MaxTextLength)
        {
            throw new DomainException(
                "CHAT_MESSAGE_TOO_LONG",
                $"Nội dung tin nhắn không được vượt quá {MaxTextLength} ký tự.",
                400);
        }

        return trimmed;
    }

    private static string? NormalizeOptionalImageUrl(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
        {
            return null;
        }

        var trimmed = imageUrl.Trim();
        if (trimmed.Length > MaxImageUrlLength)
        {
            throw new DomainException(
                "INVALID_IMAGE_URL",
                "Đường dẫn hình ảnh vượt quá giới hạn cho phép.",
                400);
        }

        if (!StorageUrlResolver.IsSafeChatImageInput(trimmed))
        {
            throw new DomainException(
                "INVALID_IMAGE_URL",
                "Đường dẫn hình ảnh không hợp lệ.",
                400);
        }

        return StorageUrlResolver.TryExtractManagedObjectKey(trimmed) ?? trimmed;
    }

    private async Task<Dictionary<Guid, (long Id, string Preview, DateTimeOffset CreatedAt)>> LoadLatestMessageInfoByThreadAsync(
        IReadOnlyList<Guid> threadIds,
        CancellationToken ct)
    {
        if (threadIds.Count == 0)
        {
            return [];
        }

        var lastIds = await dbContext.DirectChatMessages
            .AsNoTracking()
            .Where(m => threadIds.Contains(m.ThreadId))
            .GroupBy(m => m.ThreadId)
            .Select(g => g.Max(m => m.Id))
            .ToListAsync(ct);

        if (lastIds.Count == 0)
        {
            return [];
        }

        var lastMessages = await dbContext.DirectChatMessages
            .AsNoTracking()
            .Where(m => lastIds.Contains(m.Id))
            .Select(m => new { m.Id, m.ThreadId, m.Text, m.ImageUrl, m.CreatedAt })
            .ToListAsync(ct);

        var result = new Dictionary<Guid, (long Id, string Preview, DateTimeOffset CreatedAt)>(lastMessages.Count);
        foreach (var msg in lastMessages)
        {
            var preview = !string.IsNullOrWhiteSpace(msg.Text)
                ? (msg.Text.Length > 80 ? $"{msg.Text[..80]}..." : msg.Text)
                : (!string.IsNullOrWhiteSpace(msg.ImageUrl) ? "[Hình ảnh]" : string.Empty);

            result[msg.ThreadId] = (msg.Id, preview, msg.CreatedAt);
        }

        return result;
    }

    private static DirectChatThreadDto MapThreadDto(
        DirectChatThread thread,
        string? lastMessagePreview,
        DateTimeOffset? lastMessageAtOverride = null) => new(
        Id: thread.Id,
        MemberId: thread.MemberId,
        MemberName: thread.Member?.FullName ?? "Hội viên",
        PtId: thread.PtId,
        PtName: thread.Pt?.FullName ?? "Huấn luyện viên",
        SubscriptionId: thread.SubscriptionId,
        SubscriptionPlanName: thread.Subscription?.PtPackage?.Name,
        IsReadOnly: thread.IsReadOnly,
        ReadOnlyReason: thread.ReadOnlyReason,
        LastMessageAt: lastMessageAtOverride ?? thread.LastMessageAt,
        LastMessagePreview: lastMessagePreview,
        CreatedAt: thread.CreatedAt,
        UpdatedAt: thread.UpdatedAt);

    private async Task<DirectChatMessageDto> MapMessageDtoAsync(
        DirectChatMessage message,
        DirectChatThread thread,
        CancellationToken ct)
    {
        var senderName = message.Sender?.FullName
            ?? (message.SenderId == thread.MemberId
                ? thread.Member?.FullName ?? "Hội viên"
                : message.SenderId == thread.PtId
                    ? thread.Pt?.FullName ?? "Huấn luyện viên"
                    : "Người dùng");

        var senderRole = message.Sender?.Role.ToString()
            ?? (message.SenderId == thread.PtId ? nameof(UserRole.PT) : nameof(UserRole.Member));

        var resolvedImageUrl = await StorageUrlResolver.ResolveMediaUrlAsync(
            fileStorage,
            message.ImageUrl,
            TimeSpan.FromHours(12),
            ct);

        return new DirectChatMessageDto(
            Id: message.Id,
            ThreadId: thread.Id,
            SenderId: message.SenderId,
            SenderName: senderName,
            SenderRole: senderRole,
            Text: message.Text,
            ImageUrl: resolvedImageUrl,
            CreatedAt: message.CreatedAt);
    }

    private async Task<DirectChatMessageDto> MapMessageDtoAsync(
        DirectChatMessage message,
        DirectChatThread thread,
        Guid senderId,
        UserRole senderRole,
        CancellationToken ct)
    {
        var senderName = senderId == thread.MemberId
            ? thread.Member?.FullName ?? "Hội viên"
            : thread.Pt?.FullName ?? "Huấn luyện viên";

        var resolvedImageUrl = await StorageUrlResolver.ResolveMediaUrlAsync(
            fileStorage,
            message.ImageUrl,
            TimeSpan.FromHours(12),
            ct);

        return new DirectChatMessageDto(
            Id: message.Id,
            ThreadId: message.ThreadId,
            SenderId: message.SenderId,
            SenderName: senderName,
            SenderRole: senderRole.ToString(),
            Text: message.Text,
            ImageUrl: resolvedImageUrl,
            CreatedAt: message.CreatedAt);
    }
}
