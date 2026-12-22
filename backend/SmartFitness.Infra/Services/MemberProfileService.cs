using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Profiles;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class MemberProfileService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService) : IMemberProfileService
{
    private static readonly DateOnly MinDateOfBirth = new(1900, 1, 1);

    public async Task<MemberProfileDto> GetProfileAsync(Guid memberId, CancellationToken ct = default)
    {
        var member = await RequireMemberUserAsync(memberId, ct);

        var profile = await dbContext.MemberProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == memberId, ct);

        var latestMeasurement = await dbContext.BodyMeasurements
            .AsNoTracking()
            .Where(m => m.MemberId == memberId)
            .OrderByDescending(m => m.MeasuredAt)
            .ThenByDescending(m => m.Id)
            .FirstOrDefaultAsync(ct);

        var activeInjuries = await dbContext.MemberInjuries
            .AsNoTracking()
            .Where(i => i.MemberId == memberId && i.IsActive)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(ct);

        return MapProfile(member, profile, latestMeasurement, activeInjuries, VietnamTime.Today);
    }

    public async Task<MemberProfileDto> UpdateProfileAsync(
        Guid memberId,
        UpdateMemberProfileRequest request,
        Guid actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var member = await RequireMemberUserAsync(memberId, ct);
        var today = VietnamTime.Today;
        var nowUtc = VietnamTime.NowUtc;

        if (request.DateOfBirth.HasValue)
        {
            if (request.DateOfBirth.Value > today)
            {
                throw new DomainException(
                    "INVALID_DATE_OF_BIRTH",
                    "Ngày sinh không được lớn hơn ngày hiện tại.",
                    400);
            }

            if (request.DateOfBirth.Value < MinDateOfBirth)
            {
                throw new DomainException(
                    "INVALID_DATE_OF_BIRTH",
                    "Ngày sinh không hợp lệ (trước năm 1900).",
                    400);
            }
        }

        BodyMetricsCalculator.ValidateHeightWeight(request.HeightCm, request.WeightKg);

        Gender? parsedGender = null;
        if (!string.IsNullOrWhiteSpace(request.Gender))
        {
            parsedGender = ParseEnumStrict<Gender>(
                request.Gender,
                "INVALID_GENDER",
                "Giới tính không hợp lệ (Male, Female hoặc Other).");
        }

        ActivityLevel? parsedActivity = null;
        if (!string.IsNullOrWhiteSpace(request.ActivityLevel))
        {
            parsedActivity = ParseEnumStrict<ActivityLevel>(
                request.ActivityLevel,
                "INVALID_ACTIVITY_LEVEL",
                "Mức độ vận động không hợp lệ (Sedentary, Moderate hoặc Active).");
        }

        FitnessGoal? parsedGoal = null;
        if (!string.IsNullOrWhiteSpace(request.Goal))
        {
            parsedGoal = ParseEnumStrict<FitnessGoal>(
                request.Goal,
                "INVALID_FITNESS_GOAL",
                "Mục tiêu tập luyện không hợp lệ (LoseFat, Maintain hoặc GainMuscle).");
        }

        var profile = await GetOrCreateMemberProfileAsync(memberId, nowUtc, ct);

        if (request.DateOfBirth.HasValue)
        {
            profile.DateOfBirth = request.DateOfBirth.Value;
        }

        if (parsedGender.HasValue)
        {
            profile.Gender = parsedGender.Value;
        }

        if (request.HeightCm.HasValue)
        {
            profile.HeightCm = Math.Round(request.HeightCm.Value, 2, MidpointRounding.AwayFromZero);
        }

        if (request.WeightKg.HasValue)
        {
            profile.WeightKg = Math.Round(request.WeightKg.Value, 2, MidpointRounding.AwayFromZero);
        }

        if (parsedActivity.HasValue)
        {
            profile.ActivityLevel = parsedActivity.Value;
        }

        if (parsedGoal.HasValue)
        {
            profile.Goal = parsedGoal.Value;
        }

        profile.UpdatedAt = nowUtc;
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: actorRole,
            action: "MEMBER_PROFILE_UPDATED",
            entity: "MemberProfile",
            entityId: memberId.ToString(),
            metadata: new
            {
                hasDateOfBirth = profile.DateOfBirth.HasValue,
                gender = profile.Gender?.ToString(),
                activityLevel = profile.ActivityLevel.ToString(),
                goal = profile.Goal.ToString(),
                hasHeightCm = profile.HeightCm.HasValue,
                hasWeightKg = profile.WeightKg.HasValue
            },
            ipAddress: ipAddress,
            ct: ct);

        var latestMeasurement = await dbContext.BodyMeasurements
            .AsNoTracking()
            .Where(m => m.MemberId == memberId)
            .OrderByDescending(m => m.MeasuredAt)
            .ThenByDescending(m => m.Id)
            .FirstOrDefaultAsync(ct);

        var activeInjuries = await dbContext.MemberInjuries
            .AsNoTracking()
            .Where(i => i.MemberId == memberId && i.IsActive)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(ct);

        return MapProfile(member, profile, latestMeasurement, activeInjuries, today);
    }

    public async Task<IReadOnlyList<BodyMeasurementDto>> ListBodyMeasurementsAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        await RequireMemberUserAsync(memberId, ct);

        var rows = await dbContext.BodyMeasurements
            .AsNoTracking()
            .Where(m => m.MemberId == memberId)
            .OrderByDescending(m => m.MeasuredAt)
            .ThenByDescending(m => m.Id)
            .ToListAsync(ct);

        return rows.Select(MapMeasurement).ToList();
    }

    public async Task<BodyMeasurementDto> AddBodyMeasurementAsync(
        Guid memberId,
        AddBodyMeasurementRequest request,
        Guid actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default)
    {
        await RequireMemberUserAsync(memberId, ct);

        var nowUtc = VietnamTime.NowUtc;
        var today = VietnamTime.Today;

        if (request.MeasuredAt.HasValue && request.MeasuredAt.Value > nowUtc.AddMinutes(5))
        {
            throw new DomainException(
                "INVALID_MEASURED_AT",
                "Thời điểm đo chỉ số không được nằm trong tương lai.",
                400);
        }

        var profile = await GetOrCreateMemberProfileAsync(memberId, nowUtc, ct);

        // Luôn tính lại BMI/REE/TDEE phía server theo ngày hiện tại tại Việt Nam (BR-06).
        var result = BodyMetricsCalculator.Calculate(
            dob: profile.DateOfBirth,
            gender: profile.Gender,
            heightCm: request.HeightCm,
            weightKg: request.WeightKg,
            activityLevel: profile.ActivityLevel,
            today: today);

        var measurement = new BodyMeasurement
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            HeightCm = Math.Round(request.HeightCm, 2, MidpointRounding.AwayFromZero),
            WeightKg = Math.Round(request.WeightKg, 2, MidpointRounding.AwayFromZero),
            Bmi = result.Bmi,
            ReeKcal = result.ReeKcal,
            TdeeKcal = result.TdeeKcal,
            IsUnder18 = result.IsUnder18,
            FormulaVersion = result.FormulaVersion,
            MeasuredAt = request.MeasuredAt?.ToUniversalTime() ?? nowUtc
        };

        // Append-only snapshot: luôn thêm bản ghi mới, không bao giờ ghi đè lịch sử cũ.
        dbContext.BodyMeasurements.Add(measurement);

        profile.HeightCm = measurement.HeightCm;
        profile.WeightKg = measurement.WeightKg;
        profile.UpdatedAt = nowUtc;

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: actorRole,
            action: "MEMBER_BODY_MEASUREMENT_ADDED",
            entity: "BodyMeasurement",
            entityId: measurement.Id.ToString(),
            metadata: new
            {
                memberId,
                bmi = measurement.Bmi,
                isUnder18 = measurement.IsUnder18,
                formulaVersion = measurement.FormulaVersion
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapMeasurement(measurement);
    }

    public async Task<IReadOnlyList<MemberInjuryDto>> ListInjuriesAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        await RequireMemberUserAsync(memberId, ct);

        var rows = await dbContext.MemberInjuries
            .AsNoTracking()
            .Where(i => i.MemberId == memberId)
            .OrderByDescending(i => i.IsActive)
            .ThenByDescending(i => i.CreatedAt)
            .ToListAsync(ct);

        return rows.Select(MapInjury).ToList();
    }

    public async Task<MemberInjuryDto> AddInjuryAsync(
        Guid memberId,
        AddInjuryRequest request,
        Guid actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default)
    {
        await RequireMemberUserAsync(memberId, ct);

        if (!InjuryCatalog.TryGet(request.InjuryCode, out var catalogItem) || catalogItem is null)
        {
            throw new DomainException(
                "INVALID_INJURY_CODE",
                "Mã chấn thương không hợp lệ. Vui lòng chọn từ danh mục chuẩn của hệ thống.",
                400);
        }

        var severity = ParseEnumStrict<InjurySeverity>(
            request.Severity,
            "INVALID_INJURY_SEVERITY",
            "Mức độ chấn thương không hợp lệ (Mild, Moderate hoặc Severe).");

        var note = NormalizeNote(request.Note);
        var nowUtc = VietnamTime.NowUtc;

        var injury = new MemberInjury
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            InjuryCode = catalogItem.Code,
            Severity = severity,
            Note = note,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.MemberInjuries.Add(injury);

        // BR-25: Bật cờ cảnh báo chấn thương mà không xóa hoặc ghi đè giáo án/lịch sử hiện có.
        var profile = await GetOrCreateMemberProfileAsync(memberId, nowUtc, ct);
        profile.HasActiveInjuryAlert = true;
        profile.UpdatedAt = nowUtc;

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: actorRole,
            action: "MEMBER_INJURY_ADDED",
            entity: "MemberInjury",
            entityId: injury.Id.ToString(),
            metadata: new
            {
                memberId,
                injuryCode = injury.InjuryCode,
                severity = injury.Severity.ToString(),
                hasActiveInjuryAlert = true
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapInjury(injury);
    }

    public async Task<MemberInjuryDto> UpdateInjuryAsync(
        Guid memberId,
        Guid injuryId,
        UpdateInjuryRequest request,
        Guid actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default)
    {
        await RequireMemberUserAsync(memberId, ct);

        var injury = await dbContext.MemberInjuries
            .FirstOrDefaultAsync(i => i.Id == injuryId && i.MemberId == memberId, ct);

        if (injury is null)
        {
            throw new DomainException("INJURY_NOT_FOUND", "Không tìm thấy hồ sơ chấn thương.", 404);
        }

        if (!string.IsNullOrWhiteSpace(request.Severity))
        {
            injury.Severity = ParseEnumStrict<InjurySeverity>(
                request.Severity,
                "INVALID_INJURY_SEVERITY",
                "Mức độ chấn thương không hợp lệ (Mild, Moderate hoặc Severe).");
        }

        if (request.Note is not null)
        {
            injury.Note = NormalizeNote(request.Note);
        }

        if (request.IsActive.HasValue)
        {
            injury.IsActive = request.IsActive.Value;
        }

        var nowUtc = VietnamTime.NowUtc;
        injury.UpdatedAt = nowUtc;

        var hasOtherActive = await dbContext.MemberInjuries
            .AnyAsync(i => i.MemberId == memberId && i.Id != injury.Id && i.IsActive, ct);

        var profile = await GetOrCreateMemberProfileAsync(memberId, nowUtc, ct);
        profile.HasActiveInjuryAlert = injury.IsActive || hasOtherActive;
        profile.UpdatedAt = nowUtc;

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: actorRole,
            action: "MEMBER_INJURY_UPDATED",
            entity: "MemberInjury",
            entityId: injury.Id.ToString(),
            metadata: new
            {
                memberId,
                injuryCode = injury.InjuryCode,
                severity = injury.Severity.ToString(),
                isActive = injury.IsActive,
                hasActiveInjuryAlert = profile.HasActiveInjuryAlert
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapInjury(injury);
    }

    private async Task<User> RequireMemberUserAsync(Guid memberId, CancellationToken ct)
    {
        var member = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct);

        if (member is null)
        {
            throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy hội viên.", 404);
        }

        return member;
    }

    private async Task<MemberProfile> GetOrCreateMemberProfileAsync(
        Guid memberId,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var profile = await dbContext.MemberProfiles
            .FirstOrDefaultAsync(p => p.UserId == memberId, ct);

        if (profile is not null)
        {
            return profile;
        }

        profile = new MemberProfile
        {
            UserId = memberId,
            ActivityLevel = ActivityLevel.Sedentary,
            Goal = FitnessGoal.Maintain,
            HasActiveInjuryAlert = false,
            UpdatedAt = nowUtc
        };

        dbContext.MemberProfiles.Add(profile);
        return profile;
    }

    private static TEnum ParseEnumStrict<TEnum>(string rawValue, string errorCode, string errorMessage)
        where TEnum : struct, Enum
    {
        var trimmed = rawValue.Trim();
        if (int.TryParse(trimmed, out _) ||
            !Enum.TryParse<TEnum>(trimmed, ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(parsed))
        {
            throw new DomainException(errorCode, errorMessage, 400);
        }

        return parsed;
    }

    private static string? NormalizeNote(string? rawNote)
    {
        if (string.IsNullOrWhiteSpace(rawNote))
        {
            return null;
        }

        var trimmed = rawNote.Trim();
        if (trimmed.Length > 500)
        {
            throw new DomainException(
                "INVALID_INJURY_NOTE",
                "Ghi chú chấn thương không được vượt quá 500 ký tự.",
                400);
        }

        return trimmed;
    }

    private static MemberProfileDto MapProfile(
        User member,
        MemberProfile? profile,
        BodyMeasurement? latestMeasurement,
        IReadOnlyList<MemberInjury> activeInjuries,
        DateOnly today)
    {
        int? ageYears = null;
        var isUnder18 = false;
        if (profile?.DateOfBirth is { } dob && dob <= today)
        {
            ageYears = BodyMetricsCalculator.CalculateAgeYears(dob, today);
            isUnder18 = ageYears.Value < 18;
        }

        return new MemberProfileDto(
            UserId: member.Id,
            FullName: member.FullName,
            Email: member.Email,
            Phone: member.Phone,
            DateOfBirth: profile?.DateOfBirth,
            Gender: profile?.Gender?.ToString(),
            HeightCm: profile?.HeightCm,
            WeightKg: profile?.WeightKg,
            ActivityLevel: (profile?.ActivityLevel ?? ActivityLevel.Sedentary).ToString(),
            Goal: (profile?.Goal ?? FitnessGoal.Maintain).ToString(),
            HasActiveInjuryAlert: profile?.HasActiveInjuryAlert ?? activeInjuries.Count > 0,
            IsUnder18: isUnder18,
            AgeYears: ageYears,
            LatestMeasurement: latestMeasurement is null ? null : MapMeasurement(latestMeasurement),
            ActiveInjuries: activeInjuries.Select(MapInjury).ToList(),
            UpdatedAt: profile?.UpdatedAt ?? member.UpdatedAt);
    }

    private static BodyMeasurementDto MapMeasurement(BodyMeasurement m) => new(
        Id: m.Id,
        MemberId: m.MemberId,
        HeightCm: m.HeightCm,
        WeightKg: m.WeightKg,
        Bmi: m.Bmi,
        ReeKcal: m.ReeKcal,
        TdeeKcal: m.TdeeKcal,
        IsUnder18: m.IsUnder18,
        FormulaVersion: m.FormulaVersion,
        MeasuredAt: m.MeasuredAt);

    private static MemberInjuryDto MapInjury(MemberInjury injury) => new(
        Id: injury.Id,
        MemberId: injury.MemberId,
        InjuryCode: injury.InjuryCode,
        InjuryLabelVi: InjuryCatalog.GetLabelVi(injury.InjuryCode),
        Severity: injury.Severity.ToString(),
        Note: injury.Note,
        IsActive: injury.IsActive,
        CreatedAt: injury.CreatedAt,
        UpdatedAt: injury.UpdatedAt);
}
