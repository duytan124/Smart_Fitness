using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Workout;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class WorkoutSessionService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService) : IWorkoutSessionService
{
    public const int MinRestSeconds = 5;
    public const int MaxRestSeconds = 600;
    public const int MaxNoteLength = 500;
    public const int MaxSyncBatchSize = 200;
    public const int MaxPlannedExercisesPerDay = 40;
    public const int MaxTargetSetsPerExercise = 50;
    private const int RecentSessionsLimit = 20;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public const string SyncStatusCreated = "Created";
    public const string SyncStatusDuplicateSkipped = "DuplicateSkipped";
    public const string SyncStatusUpdated = "Updated";
    public const string SyncStatusConflict = "Conflict";

    public async Task<WorkoutSessionDto> StartSessionAsync(
        Guid memberId,
        StartWorkoutSessionRequest req,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(req);

        var memberExists = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct);
        if (!memberExists)
        {
            throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy tài khoản hội viên.", 404);
        }

        WorkoutPlan? plan = null;
        if (req.PlanId.HasValue)
        {
            plan = await dbContext.WorkoutPlans
                .AsNoTracking()
                .Include(p => p.Items)
                .FirstOrDefaultAsync(p => p.Id == req.PlanId.Value, ct);
            if (plan is null)
            {
                throw new DomainException("WORKOUT_PLAN_NOT_FOUND", "Không tìm thấy giáo án tập luyện.", 404);
            }

            if (plan.MemberId != memberId)
            {
                throw new DomainException(
                    "FORBIDDEN",
                    "Bạn không có quyền bắt đầu buổi tập theo giáo án của hội viên khác.",
                    403);
            }
        }

        if (req.BookingId.HasValue)
        {
            var booking = await dbContext.PtBookings
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == req.BookingId.Value, ct);
            if (booking is null)
            {
                throw new DomainException("BOOKING_NOT_FOUND", "Không tìm thấy lịch đặt PT.", 404);
            }

            if (booking.MemberId != memberId)
            {
                throw new DomainException(
                    "FORBIDDEN",
                    "Bạn không có quyền gắn lịch đặt PT của hội viên khác vào buổi tập.",
                    403);
            }
        }

        var note = NormalizeAndValidateNote(req.Note);
        var nowUtc = VietnamTime.NowUtc;
        var vietnamDate = DateOnly.FromDateTime(VietnamTime.ToVietnamTime(nowUtc).DateTime);
        var plannedTargets = await ResolvePlannedExerciseTargetsAsync(req, plan, vietnamDate, ct);

        // BR-34: Buổi tự tập của hội viên không bị giới hạn 120 phút.
        var session = new WorkoutSession
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            PlanId = req.PlanId,
            BookingId = req.BookingId,
            StartedAt = nowUtc,
            FinishedAt = null,
            VietnamDate = vietnamDate,
            Note = note,
            PlannedExercisesJson = JsonSerializer.Serialize(plannedTargets, JsonOptions),
            PlannedExerciseCount = plannedTargets.Count,
            IsDailyPlanCompleted = false
        };

        dbContext.WorkoutSessions.Add(session);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: nameof(UserRole.Member),
            action: "WORKOUT_SESSION_STARTED",
            entity: "WorkoutSession",
            entityId: session.Id.ToString(),
            metadata: new
            {
                sessionId = session.Id,
                planId = session.PlanId,
                bookingId = session.BookingId,
                vietnamDate = vietnamDate.ToString("yyyy-MM-dd"),
                plannedExerciseCount = session.PlannedExerciseCount
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapSession(session, plan?.Title, []);
    }

    public async Task<WorkoutSessionDto> FinishSessionAsync(
        Guid memberId,
        Guid sessionId,
        string? note,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var session = await dbContext.WorkoutSessions
            .Include(s => s.Plan)
            .Include(s => s.Sets)
                .ThenInclude(st => st.Exercise)
            .Include(s => s.Sets)
                .ThenInclude(st => st.SubstitutedFromExercise)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null)
        {
            throw new DomainException("WORKOUT_SESSION_NOT_FOUND", "Không tìm thấy buổi tập.", 404);
        }

        if (session.MemberId != memberId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền kết thúc buổi tập của hội viên khác.",
                403);
        }

        var evaluation = EvaluateDailyPlanCompletion(session.PlannedExercisesJson, session.Sets);

        if (!session.FinishedAt.HasValue)
        {
            var normalizedNote = NormalizeAndValidateNote(note);
            session.FinishedAt = VietnamTime.NowUtc;
            session.IsDailyPlanCompleted = evaluation.IsCompleted;
            if (normalizedNote is not null)
            {
                session.Note = normalizedNote;
            }

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: nameof(UserRole.Member),
                action: "WORKOUT_SESSION_FINISHED",
                entity: "WorkoutSession",
                entityId: session.Id.ToString(),
                metadata: new
                {
                    sessionId = session.Id,
                    setCount = session.Sets.Count,
                    plannedExerciseCount = session.PlannedExerciseCount,
                    completedExerciseCount = evaluation.CompletedCount,
                    isDailyPlanCompleted = session.IsDailyPlanCompleted,
                    durationMinutes = Math.Max(0, (int)Math.Round((session.FinishedAt.Value - session.StartedAt).TotalMinutes))
                },
                ipAddress: ipAddress,
                ct: ct);
        }

        var orderedSets = session.Sets
            .OrderBy(st => st.CompletedAt)
            .ThenBy(st => st.SetNo)
            .Select(MapSet)
            .ToList();

        return MapSession(session, session.Plan?.Title, orderedSets, evaluation.CompletedCount);
    }

    public async Task<RestTimerResponse> StartRestTimerAsync(
        Guid memberId,
        Guid sessionId,
        int restSeconds,
        CancellationToken ct = default)
    {
        var session = await dbContext.WorkoutSessions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null)
        {
            throw new DomainException("WORKOUT_SESSION_NOT_FOUND", "Không tìm thấy buổi tập.", 404);
        }

        if (session.MemberId != memberId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền sử dụng đồng hồ nghỉ cho buổi tập của hội viên khác.",
                403);
        }

        if (restSeconds < MinRestSeconds || restSeconds > MaxRestSeconds)
        {
            throw new DomainException(
                "INVALID_REST_SECONDS",
                $"Thời gian nghỉ phải nằm trong khoảng từ {MinRestSeconds} đến {MaxRestSeconds} giây.",
                400);
        }

        var nowUtc = VietnamTime.NowUtc;
        return new RestTimerResponse(
            ServerNowUtc: nowUtc,
            EndTimeUtc: nowUtc.AddSeconds(restSeconds),
            RestSeconds: restSeconds);
    }

    public async Task<WorkoutSessionDto> GetSessionByIdAsync(
        Guid memberId,
        Guid sessionId,
        CancellationToken ct = default)
    {
        var session = await dbContext.WorkoutSessions
            .AsNoTracking()
            .Include(s => s.Plan)
            .Include(s => s.Sets)
                .ThenInclude(st => st.Exercise)
            .Include(s => s.Sets)
                .ThenInclude(st => st.SubstitutedFromExercise)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null)
        {
            throw new DomainException("WORKOUT_SESSION_NOT_FOUND", "Không tìm thấy buổi tập.", 404);
        }

        if (session.MemberId != memberId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền xem buổi tập của hội viên khác.",
                403);
        }

        var orderedSets = session.Sets
            .OrderBy(st => st.CompletedAt)
            .ThenBy(st => st.SetNo)
            .Select(MapSet)
            .ToList();

        return MapSession(session, session.Plan?.Title, orderedSets);
    }

    public async Task<SyncWorkoutSetsResponse> SyncSetsBatchAsync(
        Guid memberId,
        Guid sessionId,
        SyncWorkoutSetsRequest req,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(req);

        var session = await dbContext.WorkoutSessions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null)
        {
            throw new DomainException("WORKOUT_SESSION_NOT_FOUND", "Không tìm thấy buổi tập.", 404);
        }

        if (session.MemberId != memberId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền đồng bộ hiệp tập cho buổi tập của hội viên khác.",
                403);
        }

        var items = req.Sets ?? [];
        var nowUtc = VietnamTime.NowUtc;

        if (items.Count == 0)
        {
            return new SyncWorkoutSetsResponse(
                SessionId: sessionId,
                ServerNowUtc: nowUtc,
                CreatedCount: 0,
                DuplicateSkippedCount: 0,
                UpdatedCount: 0,
                ConflictCount: 0,
                Results: []);
        }

        if (items.Count > MaxSyncBatchSize)
        {
            throw new DomainException(
                "SYNC_BATCH_TOO_LARGE",
                $"Mỗi lần đồng bộ chỉ hỗ trợ tối đa {MaxSyncBatchSize} hiệp tập.",
                400);
        }

        var referencedExerciseIds = new HashSet<Guid>();
        foreach (var item in items)
        {
            ValidateSyncItem(item);
            referencedExerciseIds.Add(item.ExerciseId);
            if (item.SubstitutedFromExerciseId.HasValue)
            {
                referencedExerciseIds.Add(item.SubstitutedFromExerciseId.Value);
            }
        }

        var exercisesById = await dbContext.Exercises
            .AsNoTracking()
            .Where(e => referencedExerciseIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, ct);

        foreach (var id in referencedExerciseIds)
        {
            if (!exercisesById.ContainsKey(id))
            {
                throw new DomainException(
                    "EXERCISE_NOT_FOUND",
                    "Có bài tập không tồn tại trong thư viện bài tập.",
                    404);
            }
        }

        var clientUuids = items.Select(i => i.ClientUuid).Distinct().ToList();
        var existingByUuid = await dbContext.WorkoutSets
            .Include(st => st.Session)
            .Include(st => st.Exercise)
            .Include(st => st.SubstitutedFromExercise)
            .Where(st => clientUuids.Contains(st.ClientUuid))
            .ToDictionaryAsync(st => st.ClientUuid, ct);

        var results = new List<WorkoutSetSyncResultItem>(items.Count);
        var overwriteLogs = new List<object>();
        var createdCount = 0;
        var skippedCount = 0;
        var updatedCount = 0;
        var conflictCount = 0;

        foreach (var item in items)
        {
            var normalizedNote = NormalizeAndValidateNote(item.Note);
            var exercise = exercisesById[item.ExerciseId];
            var substitutedExercise = item.SubstitutedFromExerciseId.HasValue
                ? exercisesById[item.SubstitutedFromExerciseId.Value]
                : null;

            if (!existingByUuid.TryGetValue(item.ClientUuid, out var existing))
            {
                var created = new WorkoutSet
                {
                    Id = Guid.NewGuid(),
                    SessionId = sessionId,
                    ClientUuid = item.ClientUuid,
                    ExerciseId = item.ExerciseId,
                    SubstitutedFromExerciseId = item.SubstitutedFromExerciseId,
                    SetNo = item.SetNo,
                    Reps = item.Reps,
                    WeightKg = item.WeightKg,
                    Rpe = item.Rpe,
                    Note = normalizedNote,
                    CompletedAt = item.CompletedAt.ToUniversalTime(),
                    SyncedAt = nowUtc
                };

                dbContext.WorkoutSets.Add(created);
                existingByUuid[item.ClientUuid] = created;
                createdCount += 1;

                results.Add(new WorkoutSetSyncResultItem(
                    ClientUuid: item.ClientUuid,
                    Status: SyncStatusCreated,
                    Message: "Đã lưu hiệp tập lên máy chủ.",
                    ServerSet: MapSet(created, exercise.Name, substitutedExercise?.Name)));
                continue;
            }

            // Không bao giờ để lộ dữ liệu hiệp tập thuộc về hội viên khác.
            var ownerMemberId = existing.Session?.MemberId ?? session.MemberId;
            if (ownerMemberId != memberId)
            {
                conflictCount += 1;
                results.Add(new WorkoutSetSyncResultItem(
                    ClientUuid: item.ClientUuid,
                    Status: SyncStatusConflict,
                    Message: "Mã định danh hiệp tập bị trùng với bản ghi ở tài khoản khác.",
                    ServerSet: null));
                continue;
            }

            var isIdentical =
                existing.ExerciseId == item.ExerciseId
                && existing.SubstitutedFromExerciseId == item.SubstitutedFromExerciseId
                && existing.SetNo == item.SetNo
                && existing.Reps == item.Reps
                && existing.WeightKg == item.WeightKg
                && existing.Rpe == item.Rpe
                && string.Equals(existing.Note, normalizedNote, StringComparison.Ordinal);

            if (isIdentical)
            {
                skippedCount += 1;
                results.Add(new WorkoutSetSyncResultItem(
                    ClientUuid: item.ClientUuid,
                    Status: SyncStatusDuplicateSkipped,
                    Message: "Hiệp tập trùng khớp đã được đồng bộ trước đó.",
                    ServerSet: MapSet(
                        existing,
                        existing.Exercise?.Name ?? exercise.Name,
                        existing.SubstitutedFromExercise?.Name
                            ?? (existing.SubstitutedFromExerciseId.HasValue
                                ? exercisesById.GetValueOrDefault(existing.SubstitutedFromExerciseId.Value)?.Name
                                : null))));
                continue;
            }

            if (!item.ForceOverwrite)
            {
                conflictCount += 1;
                results.Add(new WorkoutSetSyncResultItem(
                    ClientUuid: item.ClientUuid,
                    Status: SyncStatusConflict,
                    Message: "Phát hiện xung đột dữ liệu hiệp tập giữa thiết bị và máy chủ. Vui lòng chọn giữ bản máy chủ hoặc ghi đè.",
                    ServerSet: MapSet(
                        existing,
                        existing.Exercise?.Name ?? exercisesById.GetValueOrDefault(existing.ExerciseId)?.Name ?? string.Empty,
                        existing.SubstitutedFromExercise?.Name
                            ?? (existing.SubstitutedFromExerciseId.HasValue
                                ? exercisesById.GetValueOrDefault(existing.SubstitutedFromExerciseId.Value)?.Name
                                : null))));
                continue;
            }

            var previousReps = existing.Reps;
            var previousWeightKg = existing.WeightKg;
            var previousSetNo = existing.SetNo;
            var previousRpe = existing.Rpe;

            existing.ExerciseId = item.ExerciseId;
            existing.SubstitutedFromExerciseId = item.SubstitutedFromExerciseId;
            existing.SetNo = item.SetNo;
            existing.Reps = item.Reps;
            existing.WeightKg = item.WeightKg;
            existing.Rpe = item.Rpe;
            existing.Note = normalizedNote;
            existing.CompletedAt = item.CompletedAt.ToUniversalTime();
            existing.SyncedAt = nowUtc;

            updatedCount += 1;
            overwriteLogs.Add(new
            {
                sessionId = existing.SessionId,
                clientUuid = existing.ClientUuid,
                exerciseId = existing.ExerciseId,
                previousSetNo,
                previousReps,
                previousWeightKg,
                previousRpe,
                newSetNo = existing.SetNo,
                newReps = existing.Reps,
                newWeightKg = existing.WeightKg,
                newRpe = existing.Rpe
            });

            results.Add(new WorkoutSetSyncResultItem(
                ClientUuid: item.ClientUuid,
                Status: SyncStatusUpdated,
                Message: "Đã ghi đè hiệp tập theo lựa chọn của bạn.",
                ServerSet: MapSet(existing, exercise.Name, substitutedExercise?.Name)));
        }

        if (createdCount > 0 || updatedCount > 0)
        {
            await dbContext.SaveChangesAsync(ct);
            if (session.FinishedAt.HasValue && session.PlannedExerciseCount > 0)
            {
                await RefreshFinishedSessionCompletionAsync(sessionId, ct);
            }
        }

        foreach (var overwriteLog in overwriteLogs)
        {
            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: nameof(UserRole.Member),
                action: "WORKOUT_SET_OVERWRITTEN",
                entity: "WorkoutSet",
                entityId: sessionId.ToString(),
                metadata: overwriteLog,
                ipAddress: ipAddress,
                ct: ct);
        }

        return new SyncWorkoutSetsResponse(
            SessionId: sessionId,
            ServerNowUtc: nowUtc,
            CreatedCount: createdCount,
            DuplicateSkippedCount: skippedCount,
            UpdatedCount: updatedCount,
            ConflictCount: conflictCount,
            Results: results);
    }

    public async Task<SafeAlternativesResponse> GetSafeAlternativesAsync(
        Guid exerciseId,
        Guid memberId,
        CancellationToken ct = default)
    {
        var source = await dbContext.Exercises
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == exerciseId, ct);

        if (source is null)
        {
            throw new DomainException("EXERCISE_NOT_FOUND", "Không tìm thấy bài tập gốc.", 404);
        }

        var activeInjuryCodes = await dbContext.MemberInjuries
            .AsNoTracking()
            .Where(i => i.MemberId == memberId && i.IsActive)
            .Select(i => i.InjuryCode)
            .ToListAsync(ct);

        var injurySet = new HashSet<string>(activeInjuryCodes, StringComparer.OrdinalIgnoreCase);

        var candidateExercises = await dbContext.Exercises
            .AsNoTracking()
            .Include(e => e.Equipment)
            .Include(e => e.Contraindications)
            .Where(e =>
                e.IsActive
                && e.Id != source.Id
                && e.PrimaryMuscle == source.PrimaryMuscle)
            .ToListAsync(ct);

        // X-05 / BR-03: Loại trừ cả thiết bị không sẵn sàng lẫn bài tập chống chỉ định với chấn thương đang hoạt động.
        // Tuyệt đối không sửa đổi WorkoutPlanItem gốc.
        var alternatives = candidateExercises
            .Where(e => e.Equipment is null || e.Equipment.Status == GymEquipmentStatus.Available)
            .Where(e => !e.Contraindications.Any(c => injurySet.Contains(c.InjuryCode)))
            .OrderBy(e => e.Difficulty)
            .ThenBy(e => e.Name)
            .Select(e => new SafeAlternativeExerciseDto(
                Id: e.Id,
                Code: e.Code,
                Name: e.Name,
                PrimaryMuscle: e.PrimaryMuscle.ToString(),
                PrimaryMuscleLabel: e.PrimaryMuscle.ToVietnameseLabel(),
                Difficulty: e.Difficulty.ToString(),
                DifficultyLabel: e.Difficulty.ToVietnameseLabel(),
                SetupGuide: e.SetupGuide,
                VideoUrl: e.VideoUrl,
                ThumbnailUrl: e.ThumbnailUrl,
                EquipmentId: e.EquipmentId,
                EquipmentCode: e.Equipment?.Code,
                EquipmentName: e.Equipment?.Name,
                EquipmentStatus: e.Equipment?.Status.ToString(),
                EquipmentStatusLabel: e.Equipment?.Status.ToVietnameseLabel()))
            .ToList();

        var excludedInjuryLabels = injurySet
            .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
            .Select(InjuryCatalog.GetLabelVi)
            .ToList();

        return new SafeAlternativesResponse(
            SourceExerciseId: source.Id,
            SourceExerciseName: source.Name,
            PrimaryMuscle: source.PrimaryMuscle.ToString(),
            PrimaryMuscleLabel: source.PrimaryMuscle.ToVietnameseLabel(),
            ExcludedInjuryLabels: excludedInjuryLabels,
            OriginalPlanUnchanged: true,
            Alternatives: alternatives);
    }

    public async Task<MemberProgressResponse> GetMemberProgressAsync(
        Guid memberId,
        Guid requesterId,
        UserRole role,
        CancellationToken ct = default)
    {
        var allowed = role is UserRole.Admin or UserRole.PT
            || (role == UserRole.Member && requesterId == memberId);

        if (!allowed)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền xem tiến độ tập luyện của hội viên khác.",
                403);
        }

        if (role == UserRole.PT)
        {
            await MemberAccessGuard.EnsurePtCanAccessMemberAsync(dbContext, requesterId, memberId, ct);
        }

        var member = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct);

        if (member is null)
        {
            throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy hồ sơ hội viên.", 404);
        }

        var todayVietnam = VietnamTime.Today;

        var checkinDates = await dbContext.CheckinLogs
            .AsNoTracking()
            .Where(c => c.MemberId == memberId && c.Status == CheckinStatus.Success)
            .Select(c => c.VietnamDate)
            .ToListAsync(ct);

        var sessionRecords = await dbContext.WorkoutSessions
            .AsNoTracking()
            .Include(s => s.Plan)
            .Where(s => s.MemberId == memberId)
            .OrderByDescending(s => s.StartedAt)
            .ToListAsync(ct);

        // Chỉ tính chuỗi ngày tập (Streak) từ buổi tập khi đã kết thúc buổi VÀ hoàn thành toàn bộ bài + đủ hiệp đề ra trong ngày;
        // đồng thời vẫn giữ ghi nhận từ check-in QR hợp lệ tại quầy.
        var completedWorkoutDates = sessionRecords
            .Where(s => s.FinishedAt.HasValue && s.IsDailyPlanCompleted)
            .Select(s => s.VietnamDate);

        var allActiveDates = checkinDates.Concat(completedWorkoutDates);
        var streak = StreakCalculator.Calculate(allActiveDates, todayVietnam);

        var allSets = await dbContext.WorkoutSets
            .AsNoTracking()
            .Include(st => st.Session)
            .Include(st => st.Exercise)
            .Where(st => st.Session != null && st.Session.MemberId == memberId)
            .ToListAsync(ct);

        var setsBySessionId = allSets
            .GroupBy(st => st.SessionId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var recentSessions = sessionRecords
            .Take(RecentSessionsLimit)
            .Select(s =>
            {
                var sessionSets = setsBySessionId.GetValueOrDefault(s.Id) ?? [];
                var eval = EvaluateDailyPlanCompletion(s.PlannedExercisesJson, sessionSets);
                return new RecentWorkoutSessionSummaryDto(
                    Id: s.Id,
                    VietnamDate: s.VietnamDate,
                    StartedAt: s.StartedAt,
                    FinishedAt: s.FinishedAt,
                    PlanId: s.PlanId,
                    PlanTitle: s.Plan?.Title,
                    SetCount: sessionSets.Count,
                    TotalVolumeKg: sessionSets.Sum(st => st.Reps * st.WeightKg),
                    Note: s.Note,
                    PlannedExerciseCount: s.PlannedExerciseCount,
                    CompletedExerciseCount: eval.CompletedCount,
                    IsDailyPlanCompleted: s.IsDailyPlanCompleted);
            })
            .ToList();

        var exerciseProgress = allSets
            .Where(st => st.Session is not null && st.Exercise is not null)
            .GroupBy(st => st.ExerciseId)
            .Select(group =>
            {
                var exercise = group.First().Exercise!;
                var points = group
                    .GroupBy(st => st.Session!.VietnamDate)
                    .OrderBy(dayGroup => dayGroup.Key)
                    .Select(dayGroup => new ExerciseProgressPointDto(
                        VietnamDate: dayGroup.Key,
                        MaxWeightKg: dayGroup.Max(st => st.WeightKg),
                        TotalVolumeKg: dayGroup.Sum(st => st.Reps * st.WeightKg),
                        TotalSets: dayGroup.Count(),
                        TotalReps: dayGroup.Sum(st => st.Reps)))
                    .ToList();

                return new ExerciseProgressSummaryDto(
                    ExerciseId: exercise.Id,
                    ExerciseCode: exercise.Code,
                    ExerciseName: exercise.Name,
                    PrimaryMuscleLabel: exercise.PrimaryMuscle.ToVietnameseLabel(),
                    BestWeightKg: points.Max(p => p.MaxWeightKg),
                    BestVolumeKg: points.Max(p => p.TotalVolumeKg),
                    TotalSetsLogged: group.Count(),
                    Points: points);
            })
            .OrderByDescending(p => p.TotalSetsLogged)
            .ThenBy(p => p.ExerciseName)
            .ToList();

        return new MemberProgressResponse(
            MemberId: member.Id,
            MemberName: member.FullName,
            TodayVietnam: todayVietnam,
            Streak: streak,
            RecentSessions: recentSessions,
            ExerciseProgress: exerciseProgress);
    }

    private static void ValidateSyncItem(WorkoutSetSyncItem item)
    {
        if (item.ClientUuid == Guid.Empty)
        {
            throw new DomainException(
                "INVALID_CLIENT_UUID",
                "Mã định danh hiệp tập ngoại tuyến (clientUuid) không hợp lệ.",
                400);
        }

        if (item.ExerciseId == Guid.Empty)
        {
            throw new DomainException(
                "INVALID_EXERCISE_ID",
                "Vui lòng chọn bài tập hợp lệ cho hiệp tập.",
                400);
        }

        if (item.SetNo <= 0)
        {
            throw new DomainException(
                "INVALID_SET_NO",
                "Số thứ tự hiệp tập phải lớn hơn 0.",
                400);
        }

        if (item.Reps <= 0)
        {
            throw new DomainException(
                "INVALID_REPS",
                "Số lần lặp (reps) phải lớn hơn 0.",
                400);
        }

        if (item.WeightKg < 0)
        {
            throw new DomainException(
                "INVALID_WEIGHT_KG",
                "Mức tạ (kg) không được âm.",
                400);
        }

        if (item.Rpe.HasValue && (item.Rpe.Value < 1m || item.Rpe.Value > 10m))
        {
            throw new DomainException(
                "INVALID_RPE",
                "Chỉ số RPE phải nằm trong khoảng từ 1 đến 10.",
                400);
        }

        _ = NormalizeAndValidateNote(item.Note);
    }

    private static string? NormalizeAndValidateNote(string? rawNote)
    {
        if (string.IsNullOrWhiteSpace(rawNote))
        {
            return null;
        }

        var trimmed = rawNote.Trim();
        if (trimmed.Length > MaxNoteLength)
        {
            throw new DomainException(
                "INVALID_NOTE_LENGTH",
                $"Ghi chú không được vượt quá {MaxNoteLength} ký tự.",
                400);
        }

        return trimmed;
    }

    private async Task<List<PlannedExerciseTargetInput>> ResolvePlannedExerciseTargetsAsync(
        StartWorkoutSessionRequest req,
        WorkoutPlan? plan,
        DateOnly vietnamDate,
        CancellationToken ct)
    {
        if (req.PlannedExercises is { Count: > 0 })
        {
            if (req.PlannedExercises.Count > MaxPlannedExercisesPerDay)
            {
                throw new DomainException(
                    "INVALID_PLANNED_EXERCISES",
                    $"Mỗi buổi tập chỉ hỗ trợ tối đa {MaxPlannedExercisesPerDay} bài tập đề ra.",
                    400);
            }

            foreach (var item in req.PlannedExercises)
            {
                if (item.ExerciseId == Guid.Empty)
                {
                    throw new DomainException(
                        "INVALID_PLANNED_EXERCISES",
                        "Mã bài tập trong danh sách bài đề ra không hợp lệ.",
                        400);
                }

                if (item.TargetSets <= 0 || item.TargetSets > MaxTargetSetsPerExercise)
                {
                    throw new DomainException(
                        "INVALID_PLANNED_EXERCISES",
                        $"Số hiệp mục tiêu mỗi bài phải nằm trong khoảng từ 1 đến {MaxTargetSetsPerExercise}.",
                        400);
                }
            }

            var requestedIds = req.PlannedExercises.Select(x => x.ExerciseId).Distinct().ToList();
            var existingIds = await dbContext.Exercises
                .AsNoTracking()
                .Where(e => requestedIds.Contains(e.Id))
                .Select(e => e.Id)
                .ToListAsync(ct);

            if (existingIds.Count != requestedIds.Count)
            {
                throw new DomainException(
                    "EXERCISE_NOT_FOUND",
                    "Có bài tập đề ra không tồn tại trong thư viện bài tập.",
                    404);
            }

            return req.PlannedExercises
                .GroupBy(x => x.ExerciseId)
                .Select(g => new PlannedExerciseTargetInput(
                    ExerciseId: g.Key,
                    TargetSets: Math.Min(100, g.Sum(x => x.TargetSets))))
                .ToList();
        }

        if (plan is null || plan.Items.Count == 0)
        {
            return [];
        }

        var itemsWithExercise = plan.Items
            .Where(i => i.ExerciseId.HasValue)
            .ToList();

        if (itemsWithExercise.Count == 0)
        {
            return [];
        }

        List<WorkoutPlanItem> dayItems;
        if (req.DayIndex.HasValue)
        {
            dayItems = itemsWithExercise.Where(i => i.DayIndex == req.DayIndex.Value).ToList();
        }
        else
        {
            var weekdayIndex1Based = vietnamDate.DayOfWeek == DayOfWeek.Sunday
                ? 7
                : (int)vietnamDate.DayOfWeek;
            dayItems = itemsWithExercise.Where(i => i.DayIndex == weekdayIndex1Based).ToList();
            if (dayItems.Count == 0)
            {
                var firstDay = itemsWithExercise.Min(i => i.DayIndex);
                dayItems = itemsWithExercise.Where(i => i.DayIndex == firstDay).ToList();
            }
        }

        return dayItems
            .GroupBy(i => i.ExerciseId!.Value)
            .Select(g => new PlannedExerciseTargetInput(
                ExerciseId: g.Key,
                TargetSets: Math.Min(100, g.Sum(i => Math.Max(1, i.Sets)))))
            .ToList();
    }

    private async Task RefreshFinishedSessionCompletionAsync(Guid sessionId, CancellationToken ct)
    {
        var session = await dbContext.WorkoutSessions
            .Include(s => s.Sets)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session is null || !session.FinishedAt.HasValue || session.PlannedExerciseCount <= 0)
        {
            return;
        }

        var evaluation = EvaluateDailyPlanCompletion(session.PlannedExercisesJson, session.Sets);
        if (session.IsDailyPlanCompleted != evaluation.IsCompleted)
        {
            session.IsDailyPlanCompleted = evaluation.IsCompleted;
            await dbContext.SaveChangesAsync(ct);
        }
    }

    private static (int CompletedCount, bool IsCompleted) EvaluateDailyPlanCompletion(
        string? plannedExercisesJson,
        IEnumerable<WorkoutSet> sets) =>
        EvaluateDailyPlanCompletion(
            plannedExercisesJson,
            sets.Select(st => (st.ExerciseId, st.SubstitutedFromExerciseId)));

    private static (int CompletedCount, bool IsCompleted) EvaluateDailyPlanCompletion(
        string? plannedExercisesJson,
        IEnumerable<WorkoutSetDto> sets) =>
        EvaluateDailyPlanCompletion(
            plannedExercisesJson,
            sets.Select(st => (st.ExerciseId, st.SubstitutedFromExerciseId)));

    private static (int CompletedCount, bool IsCompleted) EvaluateDailyPlanCompletion(
        string? plannedExercisesJson,
        IEnumerable<(Guid ExerciseId, Guid? SubstitutedFromExerciseId)> setRefs)
    {
        if (string.IsNullOrWhiteSpace(plannedExercisesJson))
        {
            return (0, false);
        }

        List<PlannedExerciseTargetInput>? targets;
        try
        {
            targets = JsonSerializer.Deserialize<List<PlannedExerciseTargetInput>>(plannedExercisesJson, JsonOptions);
        }
        catch (JsonException)
        {
            return (0, false);
        }

        if (targets is null || targets.Count == 0)
        {
            return (0, false);
        }

        var setList = setRefs as IList<(Guid ExerciseId, Guid? SubstitutedFromExerciseId)> ?? setRefs.ToList();
        var completedCount = 0;

        foreach (var target in targets)
        {
            var requiredSets = Math.Max(1, target.TargetSets);
            var loggedForTarget = setList.Count(st =>
                st.ExerciseId == target.ExerciseId
                || st.SubstitutedFromExerciseId == target.ExerciseId);

            if (loggedForTarget >= requiredSets)
            {
                completedCount += 1;
            }
        }

        return (completedCount, completedCount == targets.Count);
    }

    private static WorkoutSessionDto MapSession(
        WorkoutSession session,
        string? planTitle,
        IReadOnlyList<WorkoutSetDto> sets,
        int? completedExerciseCountOverride = null)
    {
        var completedExerciseCount = completedExerciseCountOverride
            ?? EvaluateDailyPlanCompletion(session.PlannedExercisesJson, sets).CompletedCount;

        return new WorkoutSessionDto(
            Id: session.Id,
            MemberId: session.MemberId,
            PlanId: session.PlanId,
            PlanTitle: planTitle,
            BookingId: session.BookingId,
            StartedAt: session.StartedAt,
            FinishedAt: session.FinishedAt,
            VietnamDate: session.VietnamDate,
            Note: session.Note,
            IsUnlimitedDuration: true,
            Sets: sets,
            PlannedExerciseCount: session.PlannedExerciseCount,
            CompletedExerciseCount: completedExerciseCount,
            IsDailyPlanCompleted: session.IsDailyPlanCompleted);
    }

    private static WorkoutSetDto MapSet(WorkoutSet set) =>
        MapSet(
            set,
            set.Exercise?.Name ?? string.Empty,
            set.SubstitutedFromExercise?.Name);

    private static WorkoutSetDto MapSet(
        WorkoutSet set,
        string exerciseName,
        string? substitutedFromExerciseName) =>
        new(
            Id: set.Id,
            SessionId: set.SessionId,
            ClientUuid: set.ClientUuid,
            ExerciseId: set.ExerciseId,
            ExerciseName: exerciseName,
            SubstitutedFromExerciseId: set.SubstitutedFromExerciseId,
            SubstitutedFromExerciseName: substitutedFromExerciseName,
            SetNo: set.SetNo,
            Reps: set.Reps,
            WeightKg: set.WeightKg,
            Rpe: set.Rpe,
            Note: set.Note,
            CompletedAt: set.CompletedAt,
            SyncedAt: set.SyncedAt);
}
