using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Workout;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class WorkoutPlanService(
    SmartFitnessDbContext dbContext,
    IAiExtractClient aiExtractClient,
    IEventLogService eventLogService,
    AiServiceOptions aiServiceOptions) : IWorkoutPlanService
{
    public const int MaxExtractFileBytes = 10 * 1024 * 1024;
    private const int MaxTitleLength = 150;
    private const int MaxDescriptionLength = 1000;
    private const int MaxDisplayNameLength = 150;
    private const int MaxRepsLength = 32;
    private const int MaxNoteLength = 500;
    private const int StreamCopyBufferSize = 81920;

    private const string ReviewRequiredMessage =
        "Huấn luyện viên bắt buộc rà soát và xác nhận bản bóc tách AI trước khi lưu chính thức.";

    private const string PrimarySourceNote =
        "Giáo án do Huấn luyện viên (PT) xây dựng luôn là lộ trình mặc định chính. Lộ trình gợi ý AI (nếu có) chỉ mang tính tham khảo.";

    private static readonly HashSet<string> AllowedExtractExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx",
        ".pdf"
    };

    public async Task<AiExtractResponseDto> ExtractDraftFromFileAsync(
        Guid ptId,
        string fileName,
        long fileSize,
        Stream content,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var safeFileName = Path.GetFileName((fileName ?? string.Empty).Trim());
        var ext = Path.GetExtension(safeFileName);
        if (string.IsNullOrEmpty(safeFileName) || !AllowedExtractExtensions.Contains(ext))
        {
            throw new DomainException(
                "INVALID_EXTRACT_FILE",
                "Chỉ hỗ trợ tệp giáo án định dạng .docx hoặc .pdf.",
                400);
        }

        if (fileSize <= 0)
        {
            throw new DomainException(
                "INVALID_EXTRACT_FILE",
                "Tệp giáo án bị rỗng hoặc không hợp lệ.",
                400);
        }

        if (fileSize > MaxExtractFileBytes)
        {
            throw new DomainException(
                "FILE_TOO_LARGE",
                "Dung lượng tệp vượt quá giới hạn tối đa 10 MB.",
                413);
        }

        var dailyLimit = aiServiceOptions.DailyExtractLimitPerPt > 0
            ? aiServiceOptions.DailyExtractLimitPerPt
            : AiServiceOptions.DefaultDailyExtractLimitPerPt;
        var today = VietnamTime.Today;

        var usage = await dbContext.AiExtractUsages
            .FirstOrDefaultAsync(x => x.PtId == ptId && x.UsageDate == today, ct);

        if (usage is not null && usage.Count >= dailyLimit)
        {
            throw new DomainException(
                "EXTRACT_DAILY_LIMIT",
                $"Bạn đã đạt giới hạn {dailyLimit} lượt bóc tách giáo án hôm nay.",
                429);
        }

        await using var buffer = new MemoryStream((int)Math.Min(fileSize, 1024 * 1024));
        var chunk = new byte[StreamCopyBufferSize];
        long totalRead = 0;

        while (true)
        {
            var read = await content.ReadAsync(chunk, ct);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
            if (totalRead > MaxExtractFileBytes)
            {
                throw new DomainException(
                    "FILE_TOO_LARGE",
                    "Dung lượng tệp vượt quá giới hạn tối đa 10 MB.",
                    413);
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }

        if (totalRead == 0)
        {
            throw new DomainException(
                "INVALID_EXTRACT_FILE",
                "Tệp giáo án bị rỗng hoặc không hợp lệ.",
                400);
        }

        var catalog = await dbContext.Exercises
            .AsNoTracking()
            .Where(e => e.IsActive)
            .OrderBy(e => e.Name)
            .Select(e => new AiExtractCatalogItem(e.Id, e.Name, e.Code))
            .ToListAsync(ct);

        var items = await aiExtractClient.ExtractAsync(
            safeFileName,
            buffer.ToArray(),
            catalog,
            ct);

        // Chỉ trừ hạn mức sau khi AI bóc tách thành công (timeout/lỗi không trừ lượt của PT).
        if (usage is null)
        {
            usage = new AiExtractUsage
            {
                PtId = ptId,
                UsageDate = today,
                Count = 1
            };
            dbContext.AiExtractUsages.Add(usage);
        }
        else
        {
            usage.Count += 1;
        }

        await dbContext.SaveChangesAsync(ct);

        var remaining = Math.Max(0, dailyLimit - usage.Count);

        await eventLogService.LogAsync(
            actorId: ptId,
            actorRole: nameof(UserRole.PT),
            action: "WORKOUT_PLAN_AI_EXTRACTED",
            entity: "WorkoutPlanExtract",
            entityId: $"{ptId:N}:{today:yyyyMMdd}",
            metadata: new
            {
                fileExtension = ext.ToLowerInvariant(),
                fileSizeBytes = totalRead,
                totalItems = items.Count,
                usageDate = today.ToString("yyyy-MM-dd"),
                usedQuotaToday = usage.Count,
                remainingQuotaToday = remaining
            },
            ipAddress: ipAddress,
            ct: ct);

        return new AiExtractResponseDto(
            Filename: safeFileName,
            TotalItems: items.Count,
            DailyLimit: dailyLimit,
            UsedQuotaToday: usage.Count,
            RemainingQuotaToday: remaining,
            Items: items);
    }

    public async Task<WorkoutQuotaDto> GetTodayExtractQuotaAsync(
        Guid ptId,
        CancellationToken ct = default)
    {
        var dailyLimit = aiServiceOptions.DailyExtractLimitPerPt > 0
            ? aiServiceOptions.DailyExtractLimitPerPt
            : AiServiceOptions.DefaultDailyExtractLimitPerPt;
        var today = VietnamTime.Today;

        var used = await dbContext.AiExtractUsages
            .AsNoTracking()
            .Where(x => x.PtId == ptId && x.UsageDate == today)
            .Select(x => (int?)x.Count)
            .FirstOrDefaultAsync(ct) ?? 0;

        return new WorkoutQuotaDto(
            UsageDate: today,
            DailyLimit: dailyLimit,
            UsedToday: used,
            RemainingToday: Math.Max(0, dailyLimit - used));
    }

    public async Task<IReadOnlyList<WorkoutMemberOptionDto>> ListAvailableMembersAsync(
        Guid actorId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        List<User> members;
        if (isAdmin)
        {
            members = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Role == UserRole.Member)
                .OrderBy(u => u.FullName)
                .ToListAsync(ct);
        }
        else
        {
            var assignedIds = await dbContext.Subscriptions
                .AsNoTracking()
                .Where(s => s.AssignedPtId == actorId)
                .Select(s => s.MemberId)
                .ToListAsync(ct);

            var bookedIds = await dbContext.PtBookings
                .AsNoTracking()
                .Where(b =>
                    b.PtId == actorId &&
                    b.Status != PtBookingStatus.Cancelled &&
                    b.Status != PtBookingStatus.ExpiredApproval)
                .Select(b => b.MemberId)
                .ToListAsync(ct);

            var planIds = await dbContext.WorkoutPlans
                .AsNoTracking()
                .Where(p => p.PtId == actorId)
                .Select(p => p.MemberId)
                .ToListAsync(ct);

            var relatedIds = assignedIds
                .Concat(bookedIds)
                .Concat(planIds)
                .Distinct()
                .ToList();

            if (relatedIds.Count == 0)
            {
                return [];
            }

            members = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Role == UserRole.Member && relatedIds.Contains(u.Id))
                .OrderBy(u => u.FullName)
                .ToListAsync(ct);
        }

        var memberIds = members.Select(m => m.Id).ToList();
        var injuryMap = await LoadInjuryInfoAsync(memberIds, ct);

        return members
            .Select(m =>
            {
                var (hasAlert, labels) = injuryMap.TryGetValue(m.Id, out var info)
                    ? info
                    : (false, []);
                return new WorkoutMemberOptionDto(
                    m.Id,
                    m.FullName,
                    hasAlert,
                    labels);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<WorkoutPlanDto>> ListPlansAsync(
        Guid actorId,
        bool isAdmin,
        Guid? memberId = null,
        CancellationToken ct = default)
    {
        var query = dbContext.WorkoutPlans
            .AsNoTracking()
            .Include(p => p.Member)
            .Include(p => p.Pt)
            .Include(p => p.Items)
                .ThenInclude(i => i.Exercise)
            .AsQueryable();

        if (!isAdmin)
        {
            query = query.Where(p => p.PtId == actorId);
        }

        if (memberId.HasValue)
        {
            query = query.Where(p => p.MemberId == memberId.Value);
        }

        var plans = await query
            .OrderByDescending(p => p.UpdatedAt)
            .ToListAsync(ct);

        var injuryMap = await LoadInjuryInfoAsync(plans.Select(p => p.MemberId).Distinct().ToList(), ct);
        return plans.Select(p => MapPlan(p, injuryMap)).ToList();
    }

    public async Task<WorkoutPlanDto> GetPlanByIdAsync(
        Guid actorId,
        UserRole actorRole,
        Guid planId,
        CancellationToken ct = default)
    {
        var plan = await dbContext.WorkoutPlans
            .AsNoTracking()
            .Include(p => p.Member)
            .Include(p => p.Pt)
            .Include(p => p.Items)
                .ThenInclude(i => i.Exercise)
            .FirstOrDefaultAsync(p => p.Id == planId, ct)
            ?? throw new DomainException("WORKOUT_PLAN_NOT_FOUND", "Không tìm thấy giáo án.", 404);

        var allowed = actorRole == UserRole.Admin
            || (actorRole == UserRole.PT && plan.PtId == actorId)
            || (actorRole == UserRole.Member && plan.MemberId == actorId && plan.Status == WorkoutPlanStatus.Published);

        if (!allowed)
        {
            throw new DomainException("FORBIDDEN", "Bạn không có quyền xem giáo án này.", 403);
        }

        var injuryMap = await LoadInjuryInfoAsync([plan.MemberId], ct);
        return MapPlan(plan, injuryMap);
    }

    public async Task<WorkoutPlanDto> CreatePlanAsync(
        Guid ptId,
        bool isAdmin,
        CreateWorkoutPlanRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (!WorkoutPlanLabels.TryParseSource(request.Source, out var source))
        {
            throw new DomainException(
                "INVALID_WORKOUT_SOURCE",
                "Nguồn giáo án không hợp lệ. Chỉ chấp nhận PtManual hoặc PtAiExtract.",
                400);
        }

        var title = ValidateRequiredText(
            request.Title,
            MaxTitleLength,
            "INVALID_PLAN_TITLE",
            "Vui lòng nhập tiêu đề giáo án.",
            $"Tiêu đề giáo án không được vượt quá {MaxTitleLength} ký tự.");
        var description = NormalizeOptionalText(
            request.Description,
            MaxDescriptionLength,
            "INVALID_PLAN_DESCRIPTION",
            $"Mô tả giáo án không được vượt quá {MaxDescriptionLength} ký tự.");

        var member = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.MemberId && u.Role == UserRole.Member, ct)
            ?? throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy hội viên.", 404);

        if (source == WorkoutPlanSource.PtAiExtract && request.Publish && !request.ReviewedByPt)
        {
            throw new DomainException("REVIEW_REQUIRED", ReviewRequiredMessage, 400);
        }

        var rawItems = request.Items ?? [];
        if (request.Publish && rawItems.Count == 0)
        {
            throw new DomainException(
                "EMPTY_WORKOUT_PLAN",
                "Giáo án xuất bản phải có ít nhất một bài tập.",
                400);
        }

        var validatedItems = await ValidateAndBuildItemsAsync(rawItems, ct);

        var nowUtc = VietnamTime.NowUtc;
        var status = request.Publish ? WorkoutPlanStatus.Published : WorkoutPlanStatus.Draft;
        var reviewedByPt = source == WorkoutPlanSource.PtManual
            ? (request.ReviewedByPt || request.Publish)
            : request.ReviewedByPt;

        if (request.Publish)
        {
            await DeactivatePreviousActivePlansAsync(member.Id, excludePlanId: null, nowUtc, ct);
        }

        var plan = new WorkoutPlan
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PtId = ptId,
            Title = title,
            Description = description,
            Source = source,
            Status = status,
            ReviewedByPt = reviewedByPt,
            ReviewedAt = reviewedByPt ? nowUtc : null,
            IsActive = request.Publish,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        foreach (var item in validatedItems)
        {
            item.PlanId = plan.Id;
            plan.Items.Add(item);
        }

        dbContext.WorkoutPlans.Add(plan);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: ptId,
            actorRole: isAdmin ? nameof(UserRole.Admin) : nameof(UserRole.PT),
            action: "WORKOUT_PLAN_CREATED",
            entity: "WorkoutPlan",
            entityId: plan.Id.ToString(),
            metadata: new
            {
                memberId = plan.MemberId,
                source = plan.Source.ToString(),
                status = plan.Status.ToString(),
                reviewedByPt = plan.ReviewedByPt,
                itemCount = plan.Items.Count
            },
            ipAddress: ipAddress,
            ct: ct);

        return await LoadMappedPlanAsync(plan.Id, ct);
    }

    public async Task<WorkoutPlanDto> UpdatePlanAsync(
        Guid actorId,
        bool isAdmin,
        Guid planId,
        UpdateWorkoutPlanRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var plan = await dbContext.WorkoutPlans
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == planId, ct)
            ?? throw new DomainException("WORKOUT_PLAN_NOT_FOUND", "Không tìm thấy giáo án.", 404);

        if (!isAdmin && plan.PtId != actorId)
        {
            throw new DomainException("FORBIDDEN", "Bạn không có quyền chỉnh sửa giáo án này.", 403);
        }

        var title = ValidateRequiredText(
            request.Title,
            MaxTitleLength,
            "INVALID_PLAN_TITLE",
            "Vui lòng nhập tiêu đề giáo án.",
            $"Tiêu đề giáo án không được vượt quá {MaxTitleLength} ký tự.");
        var description = NormalizeOptionalText(
            request.Description,
            MaxDescriptionLength,
            "INVALID_PLAN_DESCRIPTION",
            $"Mô tả giáo án không được vượt quá {MaxDescriptionLength} ký tự.");

        if (plan.Source == WorkoutPlanSource.PtAiExtract &&
            plan.Status == WorkoutPlanStatus.Published &&
            request.ReviewedByPt == false)
        {
            throw new DomainException("REVIEW_REQUIRED", ReviewRequiredMessage, 400);
        }

        var rawItems = request.Items ?? [];
        if (plan.Status == WorkoutPlanStatus.Published && rawItems.Count == 0)
        {
            throw new DomainException(
                "EMPTY_WORKOUT_PLAN",
                "Giáo án đã xuất bản phải có ít nhất một bài tập.",
                400);
        }

        var validatedItems = await ValidateAndBuildItemsAsync(rawItems, ct);
        var nowUtc = VietnamTime.NowUtc;

        plan.Title = title;
        plan.Description = description;
        if (request.ReviewedByPt.HasValue)
        {
            plan.ReviewedByPt = request.ReviewedByPt.Value;
            plan.ReviewedAt = request.ReviewedByPt.Value ? nowUtc : null;
        }

        dbContext.WorkoutPlanItems.RemoveRange(plan.Items);
        plan.Items.Clear();
        foreach (var item in validatedItems)
        {
            item.PlanId = plan.Id;
            plan.Items.Add(item);
        }

        plan.UpdatedAt = nowUtc;
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: isAdmin ? nameof(UserRole.Admin) : nameof(UserRole.PT),
            action: "WORKOUT_PLAN_UPDATED",
            entity: "WorkoutPlan",
            entityId: plan.Id.ToString(),
            metadata: new
            {
                memberId = plan.MemberId,
                source = plan.Source.ToString(),
                status = plan.Status.ToString(),
                reviewedByPt = plan.ReviewedByPt,
                itemCount = plan.Items.Count
            },
            ipAddress: ipAddress,
            ct: ct);

        return await LoadMappedPlanAsync(plan.Id, ct);
    }

    public async Task<WorkoutPlanDto> PublishPlanAsync(
        Guid actorId,
        bool isAdmin,
        Guid planId,
        bool reviewedByPt,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var plan = await dbContext.WorkoutPlans
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == planId, ct)
            ?? throw new DomainException("WORKOUT_PLAN_NOT_FOUND", "Không tìm thấy giáo án.", 404);

        if (!isAdmin && plan.PtId != actorId)
        {
            throw new DomainException("FORBIDDEN", "Bạn không có quyền xuất bản giáo án này.", 403);
        }

        if (plan.Source == WorkoutPlanSource.PtAiExtract && !reviewedByPt)
        {
            throw new DomainException("REVIEW_REQUIRED", ReviewRequiredMessage, 400);
        }

        if (plan.Items.Count == 0)
        {
            throw new DomainException(
                "EMPTY_WORKOUT_PLAN",
                "Giáo án xuất bản phải có ít nhất một bài tập.",
                400);
        }

        var nowUtc = VietnamTime.NowUtc;
        await DeactivatePreviousActivePlansAsync(plan.MemberId, excludePlanId: plan.Id, nowUtc, ct);

        plan.Status = WorkoutPlanStatus.Published;
        plan.IsActive = true;
        plan.ReviewedByPt = plan.Source == WorkoutPlanSource.PtManual ? true : reviewedByPt;
        plan.ReviewedAt = plan.ReviewedByPt ? nowUtc : null;
        plan.UpdatedAt = nowUtc;

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: isAdmin ? nameof(UserRole.Admin) : nameof(UserRole.PT),
            action: "WORKOUT_PLAN_PUBLISHED",
            entity: "WorkoutPlan",
            entityId: plan.Id.ToString(),
            metadata: new
            {
                memberId = plan.MemberId,
                source = plan.Source.ToString(),
                reviewedByPt = plan.ReviewedByPt,
                itemCount = plan.Items.Count
            },
            ipAddress: ipAddress,
            ct: ct);

        return await LoadMappedPlanAsync(plan.Id, ct);
    }

    public async Task<MemberActiveWorkoutPlanResponse> GetMemberActivePlanAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var injuryMap = await LoadInjuryInfoAsync([memberId], ct);
        var (hasAlert, labels) = injuryMap.TryGetValue(memberId, out var info)
            ? info
            : (false, []);

        var activePlan = await dbContext.WorkoutPlans
            .AsNoTracking()
            .Include(p => p.Member)
            .Include(p => p.Pt)
            .Include(p => p.Items)
                .ThenInclude(i => i.Exercise)
            .Where(p =>
                p.MemberId == memberId
                && p.Status == WorkoutPlanStatus.Published
                && p.IsActive)
            .OrderByDescending(p => p.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        return new MemberActiveWorkoutPlanResponse(
            ActivePlan: activePlan is null ? null : MapPlan(activePlan, injuryMap),
            HasActiveInjuryAlert: hasAlert,
            ActiveInjuryLabels: labels,
            PrimarySourceNote: PrimarySourceNote);
    }

    private async Task DeactivatePreviousActivePlansAsync(
        Guid memberId,
        Guid? excludePlanId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var query = dbContext.WorkoutPlans
            .Where(p => p.MemberId == memberId && p.IsActive);

        if (excludePlanId.HasValue)
        {
            query = query.Where(p => p.Id != excludePlanId.Value);
        }

        var existingActive = await query.ToListAsync(ct);
        foreach (var oldPlan in existingActive)
        {
            oldPlan.IsActive = false;
            oldPlan.UpdatedAt = nowUtc;
        }
    }

    private async Task<List<WorkoutPlanItem>> ValidateAndBuildItemsAsync(
        IReadOnlyList<WorkoutPlanItemInput> inputs,
        CancellationToken ct)
    {
        if (inputs.Count == 0)
        {
            return [];
        }

        var requestedExerciseIds = inputs
            .Where(i => i.ExerciseId.HasValue)
            .Select(i => i.ExerciseId!.Value)
            .Distinct()
            .ToList();

        var existingExerciseIds = new HashSet<Guid>();
        if (requestedExerciseIds.Count > 0)
        {
            var found = await dbContext.Exercises
                .AsNoTracking()
                .Where(e => requestedExerciseIds.Contains(e.Id))
                .Select(e => e.Id)
                .ToListAsync(ct);
            existingExerciseIds = found.ToHashSet();
        }

        var result = new List<WorkoutPlanItem>(inputs.Count);
        for (var idx = 0; idx < inputs.Count; idx++)
        {
            var input = inputs[idx];
            if (input.DayIndex < 1)
            {
                throw new DomainException(
                    "INVALID_PLAN_ITEM",
                    "Ngày tập (DayIndex) phải lớn hơn hoặc bằng 1.",
                    400);
            }

            if (input.Sets < 1)
            {
                throw new DomainException(
                    "INVALID_PLAN_ITEM",
                    "Số hiệp (Sets) phải lớn hơn hoặc bằng 1.",
                    400);
            }

            if (input.RestSeconds < 0)
            {
                throw new DomainException(
                    "INVALID_PLAN_ITEM",
                    "Thời gian nghỉ (giây) không được âm.",
                    400);
            }

            var displayName = ValidateRequiredText(
                input.DisplayName,
                MaxDisplayNameLength,
                "INVALID_PLAN_ITEM",
                "Vui lòng nhập tên bài tập trong giáo án.",
                $"Tên bài tập không được vượt quá {MaxDisplayNameLength} ký tự.");

            var reps = ValidateRequiredText(
                input.Reps,
                MaxRepsLength,
                "INVALID_PLAN_ITEM",
                "Vui lòng nhập số lần lặp (Reps).",
                $"Số lần lặp không được vượt quá {MaxRepsLength} ký tự.");

            var note = NormalizeOptionalText(
                input.Note,
                MaxNoteLength,
                "INVALID_PLAN_ITEM",
                $"Ghi chú bài tập không được vượt quá {MaxNoteLength} ký tự.");

            if (input.ExerciseId.HasValue && !existingExerciseIds.Contains(input.ExerciseId.Value))
            {
                throw new DomainException(
                    "INVALID_EXERCISE",
                    "Bài tập liên kết không tồn tại trong thư viện.",
                    400);
            }

            result.Add(new WorkoutPlanItem
            {
                Id = Guid.NewGuid(),
                DayIndex = input.DayIndex,
                OrderIndex = input.OrderIndex >= 1 ? input.OrderIndex : idx + 1,
                ExerciseId = input.ExerciseId,
                DisplayName = displayName,
                Sets = input.Sets,
                Reps = reps,
                RestSeconds = input.RestSeconds,
                Note = note
            });
        }

        return result;
    }

    private async Task<WorkoutPlanDto> LoadMappedPlanAsync(Guid planId, CancellationToken ct)
    {
        var loaded = await dbContext.WorkoutPlans
            .AsNoTracking()
            .Include(p => p.Member)
            .Include(p => p.Pt)
            .Include(p => p.Items)
                .ThenInclude(i => i.Exercise)
            .FirstAsync(p => p.Id == planId, ct);

        var injuryMap = await LoadInjuryInfoAsync([loaded.MemberId], ct);
        return MapPlan(loaded, injuryMap);
    }

    private async Task<Dictionary<Guid, (bool HasAlert, IReadOnlyList<string> Labels)>> LoadInjuryInfoAsync(
        IReadOnlyList<Guid> memberIds,
        CancellationToken ct)
    {
        if (memberIds.Count == 0)
        {
            return [];
        }

        var profileAlerts = await dbContext.MemberProfiles
            .AsNoTracking()
            .Where(mp => memberIds.Contains(mp.UserId))
            .ToDictionaryAsync(mp => mp.UserId, mp => mp.HasActiveInjuryAlert, ct);

        var injuries = await dbContext.MemberInjuries
            .AsNoTracking()
            .Where(mi => memberIds.Contains(mi.MemberId) && mi.IsActive)
            .Select(mi => new { mi.MemberId, mi.InjuryCode })
            .ToListAsync(ct);

        var groupedLabels = injuries
            .GroupBy(x => x.MemberId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<string>)g
                    .Select(x => InjuryCatalog.GetLabelVi(x.InjuryCode))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(label => label)
                    .ToList());

        var result = new Dictionary<Guid, (bool HasAlert, IReadOnlyList<string> Labels)>();
        foreach (var memberId in memberIds)
        {
            var labels = groupedLabels.TryGetValue(memberId, out var foundLabels)
                ? foundLabels
                : [];
            var profileFlag = profileAlerts.TryGetValue(memberId, out var flag) && flag;
            result[memberId] = (profileFlag || labels.Count > 0, labels);
        }

        return result;
    }

    private static WorkoutPlanDto MapPlan(
        WorkoutPlan plan,
        IReadOnlyDictionary<Guid, (bool HasAlert, IReadOnlyList<string> Labels)> injuryMap)
    {
        var (hasAlert, labels) = injuryMap.TryGetValue(plan.MemberId, out var info)
            ? info
            : (false, []);

        var items = plan.Items
            .OrderBy(i => i.DayIndex)
            .ThenBy(i => i.OrderIndex)
            .Select(i => new WorkoutPlanItemDto(
                Id: i.Id,
                DayIndex: i.DayIndex,
                OrderIndex: i.OrderIndex,
                ExerciseId: i.ExerciseId,
                ExerciseCode: i.Exercise?.Code,
                ExerciseName: i.Exercise?.Name,
                DisplayName: i.DisplayName,
                Sets: i.Sets,
                Reps: i.Reps,
                RestSeconds: i.RestSeconds,
                Note: i.Note))
            .ToList();

        return new WorkoutPlanDto(
            Id: plan.Id,
            MemberId: plan.MemberId,
            MemberName: plan.Member?.FullName ?? string.Empty,
            PtId: plan.PtId,
            PtName: plan.Pt?.FullName ?? string.Empty,
            Title: plan.Title,
            Description: plan.Description,
            Source: plan.Source.ToString(),
            SourceLabel: plan.Source.ToVietnameseLabel(),
            Status: plan.Status.ToString(),
            StatusLabel: plan.Status.ToVietnameseLabel(),
            ReviewedByPt: plan.ReviewedByPt,
            ReviewedAt: plan.ReviewedAt,
            IsActive: plan.IsActive,
            HasActiveInjuryAlert: hasAlert,
            ActiveInjuryLabels: labels,
            CreatedAt: plan.CreatedAt,
            UpdatedAt: plan.UpdatedAt,
            Items: items);
    }

    private static string ValidateRequiredText(
        string? raw,
        int maxLength,
        string errorCode,
        string emptyMessage,
        string maxLengthMessage)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(errorCode, emptyMessage, 400);
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainException(errorCode, maxLengthMessage, 400);
        }

        return trimmed;
    }

    private static string? NormalizeOptionalText(
        string? raw,
        int maxLength,
        string errorCode,
        string maxLengthMessage)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainException(errorCode, maxLengthMessage, 400);
        }

        return trimmed;
    }
}
