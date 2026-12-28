using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Workout;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class WorkoutSessionAndStreakTests
{
    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"workout_session_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static WorkoutSessionService CreateService(SmartFitnessDbContext db)
    {
        var eventLogService = new EventLogService(db);
        return new WorkoutSessionService(db, eventLogService);
    }

    private static async Task<(User Member, User OtherMember, User Pt, User Admin)> SeedUsersAsync(
        SmartFitnessDbContext db)
    {
        var nowUtc = VietnamTime.NowUtc;
        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = $"member-{Guid.NewGuid():N}@test.local",
            FullName = "Hội viên A",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var otherMember = new User
        {
            Id = Guid.NewGuid(),
            Email = $"other-{Guid.NewGuid():N}@test.local",
            FullName = "Hội viên B",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var pt = new User
        {
            Id = Guid.NewGuid(),
            Email = $"pt-{Guid.NewGuid():N}@test.local",
            FullName = "HLV A",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var admin = new User
        {
            Id = Guid.NewGuid(),
            Email = $"admin-{Guid.NewGuid():N}@test.local",
            FullName = "Admin A",
            PasswordHash = "hash",
            Role = UserRole.Admin,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(member, otherMember, pt, admin);
        await db.SaveChangesAsync();
        return (member, otherMember, pt, admin);
    }

    private static Exercise CreateExercise(
        string code,
        string name,
        MuscleGroup muscle,
        Guid? equipmentId = null,
        ExerciseDifficulty difficulty = ExerciseDifficulty.Intermediate)
    {
        var nowUtc = VietnamTime.NowUtc;
        return new Exercise
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = name,
            EquipmentId = equipmentId,
            PrimaryMuscle = muscle,
            Difficulty = difficulty,
            SetupGuide = "Thực hiện đúng biên độ, hít thở đều.",
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
    }

    [Fact]
    public void StreakCalculator_OneRestDay_KeepsStreak()
    {
        var mon = new DateOnly(2026, 12, 14);
        var wed = new DateOnly(2026, 12, 16);

        var result = StreakCalculator.Calculate([mon, wed], todayVietnam: wed);

        Assert.Equal(2, result.CurrentStreak);
        Assert.Equal(2, result.LongestStreak);
        Assert.Equal(wed, result.LastActiveDate);
        Assert.Equal(2, result.TotalActiveDays);
    }

    [Fact]
    public void StreakCalculator_TwoConsecutiveRestDays_ResetsStreak()
    {
        var mon = new DateOnly(2026, 12, 14);
        var thu = new DateOnly(2026, 12, 17);

        var result = StreakCalculator.Calculate([mon, thu], todayVietnam: thu);

        Assert.Equal(1, result.CurrentStreak);
        Assert.Equal(1, result.LongestStreak);
        Assert.Equal(thu, result.LastActiveDate);
        Assert.Equal(2, result.TotalActiveDays);
    }

    [Fact]
    public void StreakCalculator_LastActiveThreeDaysBeforeToday_CurrentStreakZero()
    {
        var mon = new DateOnly(2026, 12, 14);
        var wed = new DateOnly(2026, 12, 16);
        var sat = new DateOnly(2026, 12, 19);

        var result = StreakCalculator.Calculate([mon, wed], todayVietnam: sat);

        Assert.Equal(0, result.CurrentStreak);
        Assert.Equal(2, result.LongestStreak);
        Assert.Equal(wed, result.LastActiveDate);
        Assert.Equal(2, result.TotalActiveDays);
    }

    [Fact]
    public void StreakCalculator_DuplicateSameDayDates_CountedOnce()
    {
        var mon = new DateOnly(2026, 12, 14);
        var tue = new DateOnly(2026, 12, 15);

        var result = StreakCalculator.Calculate([mon, mon, mon, tue, tue], todayVietnam: tue);

        Assert.Equal(2, result.CurrentStreak);
        Assert.Equal(2, result.LongestStreak);
        Assert.Equal(2, result.TotalActiveDays);
    }

    [Fact]
    public void StreakCalculator_EmptyDates_ReturnsZeros()
    {
        var result = StreakCalculator.Calculate([], todayVietnam: new DateOnly(2026, 12, 22));

        Assert.Equal(0, result.CurrentStreak);
        Assert.Equal(0, result.LongestStreak);
        Assert.Null(result.LastActiveDate);
        Assert.Equal(0, result.TotalActiveDays);
    }

    [Fact]
    public async Task SyncSetsBatch_HandlesCreateDuplicateConflictAndForceOverwrite()
    {
        await using var db = CreateDbContext();
        var (member, otherMember, _, _) = await SeedUsersAsync(db);
        var squat = CreateExercise("BARBELL_SQUAT", "Squat tạ đòn", MuscleGroup.Legs);
        db.Exercises.Add(squat);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var session = await service.StartSessionAsync(member.Id, new StartWorkoutSessionRequest(null, null, "Buổi chân"));
        Assert.True(session.IsUnlimitedDuration);

        var uuid1 = Guid.NewGuid();
        var uuid2 = Guid.NewGuid();
        var uuid3 = Guid.NewGuid();
        var completedAt = VietnamTime.NowUtc.AddMinutes(-5);

        var batch = new SyncWorkoutSetsRequest(
        [
            new WorkoutSetSyncItem(uuid1, squat.Id, null, 1, 10, 60m, 7.5m, "Khởi động", completedAt, false),
            new WorkoutSetSyncItem(uuid2, squat.Id, null, 2, 8, 80m, 8.5m, null, completedAt.AddMinutes(2), false),
            new WorkoutSetSyncItem(uuid3, squat.Id, null, 3, 6, 90m, 9.0m, "Hiệp chính", completedAt.AddMinutes(4), false)
        ]);

        // 1. Sync lần đầu: 3Created
        var first = await service.SyncSetsBatchAsync(member.Id, session.Id, batch);
        Assert.Equal(3, first.CreatedCount);
        Assert.Equal(0, first.DuplicateSkippedCount);
        Assert.Equal(0, first.ConflictCount);
        Assert.All(first.Results, r => Assert.Equal(WorkoutSessionService.SyncStatusCreated, r.Status));
        Assert.Equal(3, await db.WorkoutSets.CountAsync());

        // 2. Gửi lại y hệt: 3 DuplicateSkipped, DB vẫn 3 dòng
        var second = await service.SyncSetsBatchAsync(member.Id, session.Id, batch);
        Assert.Equal(0, second.CreatedCount);
        Assert.Equal(3, second.DuplicateSkippedCount);
        Assert.Equal(0, second.ConflictCount);
        Assert.All(second.Results, r => Assert.Equal(WorkoutSessionService.SyncStatusDuplicateSkipped, r.Status));
        Assert.Equal(3, await db.WorkoutSets.CountAsync());

        // 3. Trùng clientUuid nhưng khác weightKg & forceOverwrite = false -> Conflict, DB giữ nguyên
        var conflictBatch = new SyncWorkoutSetsRequest(
        [
            new WorkoutSetSyncItem(uuid2, squat.Id, null, 2, 8, 85m, 9.0m, "Sửa trên thiết bị", completedAt.AddMinutes(2), false)
        ]);
        var conflict = await service.SyncSetsBatchAsync(member.Id, session.Id, conflictBatch);
        Assert.Equal(1, conflict.ConflictCount);
        Assert.Equal(0, conflict.UpdatedCount);
        Assert.Equal(WorkoutSessionService.SyncStatusConflict, conflict.Results[0].Status);
        Assert.NotNull(conflict.Results[0].ServerSet);
        Assert.Equal(80m, conflict.Results[0].ServerSet!.WeightKg);

        var untouched = await db.WorkoutSets.SingleAsync(s => s.ClientUuid == uuid2);
        Assert.Equal(80m, untouched.WeightKg);

        // 4. forceOverwrite = true -> Updated và ghi event_logs
        var overwriteBatch = new SyncWorkoutSetsRequest(
        [
            new WorkoutSetSyncItem(uuid2, squat.Id, null, 2, 8, 85m, 9.0m, "Sửa trên thiết bị", completedAt.AddMinutes(2), true)
        ]);
        var overwritten = await service.SyncSetsBatchAsync(member.Id, session.Id, overwriteBatch);
        Assert.Equal(1, overwritten.UpdatedCount);
        Assert.Equal(0, overwritten.ConflictCount);
        Assert.Equal(WorkoutSessionService.SyncStatusUpdated, overwritten.Results[0].Status);
        Assert.Equal(85m, overwritten.Results[0].ServerSet!.WeightKg);

        var updated = await db.WorkoutSets.SingleAsync(s => s.ClientUuid == uuid2);
        Assert.Equal(85m, updated.WeightKg);
        Assert.Equal("Sửa trên thiết bị", updated.Note);
        Assert.True(await db.EventLogs.AnyAsync(e => e.Action == "WORKOUT_SET_OVERWRITTEN"));

        // 5. Hội viên khác vô tình gửi trùng clientUuid -> Conflict và KHÔNG lộ dữ liệu ServerSet
        var otherSession = await service.StartSessionAsync(otherMember.Id, new StartWorkoutSessionRequest(null, null, null));
        var crossMember = await service.SyncSetsBatchAsync(
            otherMember.Id,
            otherSession.Id,
            new SyncWorkoutSetsRequest(
            [
                new WorkoutSetSyncItem(uuid1, squat.Id, null, 1, 12, 40m, null, null, completedAt, true)
            ]));
        Assert.Equal(1, crossMember.ConflictCount);
        Assert.Null(crossMember.Results[0].ServerSet);
    }

    [Fact]
    public async Task GetSafeAlternatives_ExcludesInjuredAndUnavailableEquipment_LeavesPlanUntouched()
    {
        await using var db = CreateDbContext();
        var (member, _, pt, _) = await SeedUsersAsync(db);
        var nowUtc = VietnamTime.NowUtc;

        var eqAvailable = new GymEquipment
        {
            Id = Guid.NewGuid(),
            Code = "EQ-LEG-01",
            Name = "Máy móc đùi sau",
            Zone = "Tầng 1",
            Status = GymEquipmentStatus.Available,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var eqMaintenance = new GymEquipment
        {
            Id = Guid.NewGuid(),
            Code = "EQ-LEG-02",
            Name = "Máy đạp đùi",
            Zone = "Tầng 1",
            Status = GymEquipmentStatus.Maintenance,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var sourceSquat = CreateExercise("BARBELL_SQUAT", "Squat tạ đòn", MuscleGroup.Legs);
        var injuredAlt = CreateExercise("BULGARIAN_SPLIT_SQUAT", "Split Squat", MuscleGroup.Legs);
        var maintenanceAlt = CreateExercise("LEG_PRESS", "Đạp đùi máy", MuscleGroup.Legs, eqMaintenance.Id);
        var safeMachineAlt = CreateExercise("SEATED_LEG_CURL", "Móc đùi sau ngồi", MuscleGroup.Legs, eqAvailable.Id);
        var safeBodyweightAlt = CreateExercise("GLUTE_BRIDGE", "Nâng hông Glute Bridge", MuscleGroup.Legs, null, ExerciseDifficulty.Beginner);
        var chestOtherMuscle = CreateExercise("BENCH_PRESS", "Đẩy ngực", MuscleGroup.Chest);

        db.GymEquipments.AddRange(eqAvailable, eqMaintenance);
        db.Exercises.AddRange(sourceSquat, injuredAlt, maintenanceAlt, safeMachineAlt, safeBodyweightAlt, chestOtherMuscle);

        db.MemberInjuries.Add(new MemberInjury
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            InjuryCode = InjuryCatalog.KneeInjury,
            Severity = InjurySeverity.Moderate,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        });
        db.ExerciseContraindications.Add(new ExerciseContraindication
        {
            ExerciseId = injuredAlt.Id,
            InjuryCode = InjuryCatalog.KneeInjury
        });

        var plan = new WorkoutPlan
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PtId = pt.Id,
            Title = "Giáo án chân PT",
            Source = WorkoutPlanSource.PtManual,
            Status = WorkoutPlanStatus.Published,
            ReviewedByPt = true,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var planItem = new WorkoutPlanItem
        {
            Id = Guid.NewGuid(),
            PlanId = plan.Id,
            DayIndex = 1,
            OrderIndex = 1,
            ExerciseId = sourceSquat.Id,
            DisplayName = "Squat tạ đòn",
            Sets = 4,
            Reps = "8-10",
            RestSeconds = 90
        };
        db.WorkoutPlans.Add(plan);
        db.WorkoutPlanItems.Add(planItem);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var response = await service.GetSafeAlternativesAsync(sourceSquat.Id, member.Id);

        Assert.True(response.OriginalPlanUnchanged);
        Assert.Equal(sourceSquat.Id, response.SourceExerciseId);
        Assert.Contains(InjuryCatalog.GetLabelVi(InjuryCatalog.KneeInjury), response.ExcludedInjuryLabels);

        var altIds = response.Alternatives.Select(a => a.Id).ToHashSet();
        Assert.Contains(safeMachineAlt.Id, altIds);
        Assert.Contains(safeBodyweightAlt.Id, altIds);
        Assert.DoesNotContain(sourceSquat.Id, altIds);
        Assert.DoesNotContain(injuredAlt.Id, altIds);
        Assert.DoesNotContain(maintenanceAlt.Id, altIds);
        Assert.DoesNotContain(chestOtherMuscle.Id, altIds);

        // Giáo án gốc tuyệt đối không bị thay đổi
        var reloadedItem = await db.WorkoutPlanItems.AsNoTracking().SingleAsync(i => i.Id == planItem.Id);
        Assert.Equal(sourceSquat.Id, reloadedItem.ExerciseId);
        Assert.Equal("Squat tạ đòn", reloadedItem.DisplayName);
    }

    [Fact]
    public async Task StartRestTimer_ReturnsServerAnchoredEndTimeAndValidatesBounds()
    {
        await using var db = CreateDbContext();
        var (member, _, _, _) = await SeedUsersAsync(db);
        var service = CreateService(db);

        var session = await service.StartSessionAsync(member.Id, new StartWorkoutSessionRequest(null, null, null));
        var timer = await service.StartRestTimerAsync(member.Id, session.Id, 90);

        Assert.Equal(90, timer.RestSeconds);
        Assert.Equal(timer.ServerNowUtc.AddSeconds(90), timer.EndTimeUtc);

        var lowEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.StartRestTimerAsync(member.Id, session.Id, 3));
        Assert.Equal(400, lowEx.StatusCode);

        var highEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.StartRestTimerAsync(member.Id, session.Id, 601));
        Assert.Equal(400, highEx.StatusCode);
    }

    [Fact]
    public async Task GetMemberProgress_EnforcesAccessControlAndDeduplicatesSameDayActivity()
    {
        await using var db = CreateDbContext();
        var (member, otherMember, pt, admin) = await SeedUsersAsync(db);
        var bench = CreateExercise("BENCH_PRESS", "Đẩy ngực ngang", MuscleGroup.Chest);
        db.Exercises.Add(bench);

        var today = VietnamTime.Today;
        var twoDaysAgo = today.AddDays(-2);
        var nowUtc = VietnamTime.NowUtc;

        db.CheckinLogs.AddRange(
            new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Method = CheckinMethod.Qr,
                Status = CheckinStatus.Success,
                IsFirstCheckinToday = true,
                VietnamDate = twoDaysAgo,
                CheckedInAt = nowUtc.AddDays(-2)
            },
            new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Method = CheckinMethod.Qr,
                Status = CheckinStatus.Success,
                IsFirstCheckinToday = true,
                VietnamDate = today,
                CheckedInAt = nowUtc
            },
            new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Method = CheckinMethod.Qr,
                Status = CheckinStatus.Rejected,
                RejectReason = "Hết hạn",
                VietnamDate = today.AddDays(-10),
                CheckedInAt = nowUtc.AddDays(-10)
            });

        var session = new WorkoutSession
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            StartedAt = nowUtc.AddMinutes(-30),
            FinishedAt = nowUtc,
            VietnamDate = today
        };
        db.WorkoutSessions.Add(session);
        db.WorkoutSets.Add(new WorkoutSet
        {
            Id = Guid.NewGuid(),
            SessionId = session.Id,
            ClientUuid = Guid.NewGuid(),
            ExerciseId = bench.Id,
            SetNo = 1,
            Reps = 10,
            WeightKg = 50m,
            CompletedAt = nowUtc.AddMinutes(-10),
            SyncedAt = nowUtc
        });
        db.Subscriptions.Add(new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddDays(30),
            TotalSessions = 10,
            UsedSessions = 0,
            HeldSessions = 0,
            AssignedPtId = pt.Id,
            SellerPtId = pt.Id,
            CommissionRateSnapshot = 8m,
            CreatedAt = nowUtc.AddDays(-5),
            UpdatedAt = nowUtc.AddDays(-5)
        });

        var unassignedPt = new User
        {
            Id = Guid.NewGuid(),
            Email = "unassigned-pt@test.local",
            FullName = "PT Không Phụ Trách",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Users.Add(unassignedPt);
        await db.SaveChangesAsync();

        var service = CreateService(db);

        // Hội viên khác -> 403
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.GetMemberProgressAsync(member.Id, otherMember.Id, UserRole.Member));
        Assert.Equal(403, ex.StatusCode);

        // PT không được phân công -> 403 (chống IDOR)
        var ptIdorEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.GetMemberProgressAsync(member.Id, unassignedPt.Id, UserRole.PT));
        Assert.Equal(403, ptIdorEx.StatusCode);

        // Chính hội viên, PT được phân công, Admin -> đều được phép
        var ownProgress = await service.GetMemberProgressAsync(member.Id, member.Id, UserRole.Member);
        Assert.Equal(2, ownProgress.Streak.TotalActiveDays);
        Assert.Equal(2, ownProgress.Streak.CurrentStreak);
        Assert.Single(ownProgress.ExerciseProgress);
        Assert.Equal(50m, ownProgress.ExerciseProgress[0].BestWeightKg);
        Assert.Equal(500m, ownProgress.ExerciseProgress[0].BestVolumeKg);

        var ptProgress = await service.GetMemberProgressAsync(member.Id, pt.Id, UserRole.PT);
        Assert.Equal(member.Id, ptProgress.MemberId);

        var adminProgress = await service.GetMemberProgressAsync(member.Id, admin.Id, UserRole.Admin);
        Assert.Equal(member.Id, adminProgress.MemberId);
    }

    [Fact]
    public async Task FinishSession_IsIdempotent()
    {
        await using var db = CreateDbContext();
        var (member, _, _, _) = await SeedUsersAsync(db);
        var service = CreateService(db);

        var session = await service.StartSessionAsync(member.Id, new StartWorkoutSessionRequest(null, null, null));
        var finished1 = await service.FinishSessionAsync(member.Id, session.Id, "Hoàn thành tốt");
        Assert.NotNull(finished1.FinishedAt);

        var finished2 = await service.FinishSessionAsync(member.Id, session.Id, "Ghi chú khác");
        Assert.Equal(finished1.FinishedAt, finished2.FinishedAt);
        Assert.Equal("Hoàn thành tốt", finished2.Note);
    }

    [Fact]
    public async Task DailyPlanCompletionStreak_RequiresAllPlannedExercisesAndTargetSetsFinished()
    {
        await using var db = CreateDbContext();
        var (member, _, _, _) = await SeedUsersAsync(db);
        var squat = CreateExercise("BARBELL_SQUAT", "Squat tạ đòn", MuscleGroup.Legs);
        var rdl = CreateExercise("ROMANIAN_DEADLIFT", "Romanian Deadlift", MuscleGroup.Legs);
        var legPress = CreateExercise("LEG_PRESS", "Đạp đùi máy", MuscleGroup.Legs);
        db.Exercises.AddRange(squat, rdl, legPress);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var nowUtc = VietnamTime.NowUtc;

        var planned = new PlannedExerciseTargetInput[]
        {
            new(squat.Id, 2),
            new(rdl.Id, 2),
        };

        // 1. Buổi tập mới bắt đầu, chưa kết thúc -> KHÔNG tính chuỗi
        var unfinished = await service.StartSessionAsync(
            member.Id,
            new StartWorkoutSessionRequest(null, null, "Đang tập", DayIndex: 1, PlannedExercises: planned));
        await service.SyncSetsBatchAsync(member.Id, unfinished.Id, new SyncWorkoutSetsRequest(
        [
            new WorkoutSetSyncItem(Guid.NewGuid(), squat.Id, null, 1, 10, 60m, 8m, null, nowUtc, false),
            new WorkoutSetSyncItem(Guid.NewGuid(), squat.Id, null, 2, 10, 60m, 8m, null, nowUtc.AddMinutes(2), false),
            new WorkoutSetSyncItem(Guid.NewGuid(), rdl.Id, null, 1, 10, 50m, 8m, null, nowUtc.AddMinutes(4), false),
            new WorkoutSetSyncItem(Guid.NewGuid(), rdl.Id, null, 2, 10, 50m, 8m, null, nowUtc.AddMinutes(6), false),
        ]));

        var progressUnfinished = await service.GetMemberProgressAsync(member.Id, member.Id, UserRole.Member);
        Assert.Equal(0, progressUnfinished.Streak.CurrentStreak);
        Assert.Equal(0, progressUnfinished.Streak.TotalActiveDays);

        // 2. Buổi kết thúc sớm khi mới tập đủ Squat, thiếu 1 hiệp của RDL -> vẫn lưu lịch sử nhưng KHÔNG tính chuỗi
        var incomplete = await service.StartSessionAsync(
            member.Id,
            new StartWorkoutSessionRequest(null, null, "Kết thúc sớm", DayIndex: 1, PlannedExercises: planned));
        await service.SyncSetsBatchAsync(member.Id, incomplete.Id, new SyncWorkoutSetsRequest(
        [
            new WorkoutSetSyncItem(Guid.NewGuid(), squat.Id, null, 1, 10, 60m, 8m, null, nowUtc, false),
            new WorkoutSetSyncItem(Guid.NewGuid(), squat.Id, null, 2, 10, 60m, 8m, null, nowUtc.AddMinutes(2), false),
            new WorkoutSetSyncItem(Guid.NewGuid(), rdl.Id, null, 1, 10, 50m, 8m, null, nowUtc.AddMinutes(4), false),
        ]));
        var finishedIncomplete = await service.FinishSessionAsync(member.Id, incomplete.Id, null);
        Assert.False(finishedIncomplete.IsDailyPlanCompleted);
        Assert.Equal(2, finishedIncomplete.PlannedExerciseCount);
        Assert.Equal(1, finishedIncomplete.CompletedExerciseCount);

        var progressIncomplete = await service.GetMemberProgressAsync(member.Id, member.Id, UserRole.Member);
        Assert.Equal(0, progressIncomplete.Streak.CurrentStreak);

        // 3. Buổi ngày nghỉ (0 bài tập đề ra) -> không được tính chuỗi
        var restSession = await service.StartSessionAsync(
            member.Id,
            new StartWorkoutSessionRequest(null, null, "Ngày nghỉ", DayIndex: 7, PlannedExercises: []));
        var finishedRest = await service.FinishSessionAsync(member.Id, restSession.Id, null);
        Assert.False(finishedRest.IsDailyPlanCompleted);

        // 4. Hoàn thành đủ tất cả bài & đủ số hiệp đề ra (có 1 bài đổi sang Leg Press qua SubstitutedFromExerciseId) -> ĐƯỢC tính +1 Streak
        var complete = await service.StartSessionAsync(
            member.Id,
            new StartWorkoutSessionRequest(null, null, "Hoàn thành đủ bài", DayIndex: 1, PlannedExercises: planned));
        await service.SyncSetsBatchAsync(member.Id, complete.Id, new SyncWorkoutSetsRequest(
        [
            new WorkoutSetSyncItem(Guid.NewGuid(), squat.Id, null, 1, 10, 60m, 8m, null, nowUtc, false),
            new WorkoutSetSyncItem(Guid.NewGuid(), squat.Id, null, 2, 10, 60m, 8m, null, nowUtc.AddMinutes(2), false),
            new WorkoutSetSyncItem(Guid.NewGuid(), legPress.Id, rdl.Id, 1, 12, 80m, 8m, "Đổi máy", nowUtc.AddMinutes(4), false),
            new WorkoutSetSyncItem(Guid.NewGuid(), legPress.Id, rdl.Id, 2, 12, 80m, 8.5m, "Đổi máy", nowUtc.AddMinutes(6), false),
        ]));
        var finishedComplete = await service.FinishSessionAsync(member.Id, complete.Id, null);
        Assert.True(finishedComplete.IsDailyPlanCompleted);
        Assert.Equal(2, finishedComplete.PlannedExerciseCount);
        Assert.Equal(2, finishedComplete.CompletedExerciseCount);

        var progressComplete = await service.GetMemberProgressAsync(member.Id, member.Id, UserRole.Member);
        Assert.Equal(1, progressComplete.Streak.CurrentStreak);
        Assert.Equal(1, progressComplete.Streak.TotalActiveDays);
    }

    [Fact]
    public async Task StartSessionWithPlanId_AutoResolvesDayExercisesFromPlanAndCombinesWithQrCheckin()
    {
        await using var db = CreateDbContext();
        var (member, _, pt, _) = await SeedUsersAsync(db);
        var bench = CreateExercise("BENCH_PRESS", "Đẩy ngực", MuscleGroup.Chest);
        db.Exercises.Add(bench);

        var nowUtc = VietnamTime.NowUtc;
        var today = VietnamTime.Today;
        var twoDaysAgo = today.AddDays(-2);

        var plan = new WorkoutPlan
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PtId = pt.Id,
            Title = "Giáo án Ngực",
            Source = WorkoutPlanSource.PtManual,
            Status = WorkoutPlanStatus.Published,
            ReviewedByPt = true,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.WorkoutPlans.Add(plan);
        db.WorkoutPlanItems.Add(new WorkoutPlanItem
        {
            Id = Guid.NewGuid(),
            PlanId = plan.Id,
            DayIndex = 1,
            OrderIndex = 1,
            ExerciseId = bench.Id,
            DisplayName = bench.Name,
            Sets = 2,
            Reps = "10",
            RestSeconds = 90
        });
        // Check-in QR cách đây 2 ngày (nghỉ 1 ngày vẫn giữ chuỗi)
        db.CheckinLogs.Add(new CheckinLog
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Method = CheckinMethod.Qr,
            Status = CheckinStatus.Success,
            IsFirstCheckinToday = true,
            VietnamDate = twoDaysAgo,
            CheckedInAt = nowUtc.AddDays(-2)
        });
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var session = await service.StartSessionAsync(
            member.Id,
            new StartWorkoutSessionRequest(plan.Id, null, null, DayIndex: 1));
        Assert.Equal(1, session.PlannedExerciseCount);

        await service.SyncSetsBatchAsync(member.Id, session.Id, new SyncWorkoutSetsRequest(
        [
            new WorkoutSetSyncItem(Guid.NewGuid(), bench.Id, null, 1, 10, 40m, 7m, null, nowUtc, false),
            new WorkoutSetSyncItem(Guid.NewGuid(), bench.Id, null, 2, 10, 40m, 8m, null, nowUtc.AddMinutes(2), false),
        ]));
        var finished = await service.FinishSessionAsync(member.Id, session.Id, null);
        Assert.True(finished.IsDailyPlanCompleted);

        var progress = await service.GetMemberProgressAsync(member.Id, member.Id, UserRole.Member);
        Assert.Equal(2, progress.Streak.CurrentStreak);
        Assert.Equal(2, progress.Streak.TotalActiveDays);
    }
}
