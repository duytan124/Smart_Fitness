using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Equipment;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.External;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed partial class ExerciseLibraryService(
    SmartFitnessDbContext dbContext,
    IFileStorage fileStorage,
    IEventLogService eventLogService) : IExerciseLibraryService
{
    private const int MaxCodeLength = 48;
    private const int MaxNameLength = 150;
    private const int MaxSetupGuideLength = 2000;
    private const int MaxUrlLength = 500;
    private const int StreamCopyBufferSize = 81920;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [GeneratedRegex("^[A-Z0-9_-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidCodeRegex();

    public async Task<IReadOnlyList<ExerciseDto>> ListExercisesAsync(
        MuscleGroup? primaryMuscle = null,
        Guid? equipmentId = null,
        string? search = null,
        bool includeInactive = false,
        CancellationToken ct = default)
    {
        var query = dbContext.Exercises
            .AsNoTracking()
            .Include(e => e.Equipment)
            .Include(e => e.Contraindications)
            .AsQueryable();

        if (!includeInactive)
        {
            query = query.Where(e => e.IsActive);
        }

        if (primaryMuscle.HasValue)
        {
            query = query.Where(e => e.PrimaryMuscle == primaryMuscle.Value);
        }

        if (equipmentId.HasValue)
        {
            query = query.Where(e => e.EquipmentId == equipmentId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim().ToLowerInvariant();
            query = query.Where(e =>
                e.Code.ToLower().Contains(keyword)
                || e.Name.ToLower().Contains(keyword)
                || e.SetupGuide.ToLower().Contains(keyword)
                || (e.Equipment != null && e.Equipment.Code.ToLower().Contains(keyword))
                || (e.Equipment != null && e.Equipment.Name.ToLower().Contains(keyword)));
        }

        var items = await query
            .OrderBy(e => e.PrimaryMuscle)
            .ThenBy(e => e.Name)
            .ToListAsync(ct);

        var mapped = new List<ExerciseDto>(items.Count);
        foreach (var item in items)
        {
            mapped.Add(await MapExerciseAsync(item, ct));
        }

        return mapped;
    }

    public async Task<ExerciseDto> CreateExerciseAsync(
        Guid actorId,
        CreateExerciseRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var code = NormalizeAndValidateCode(request.Code);
        var name = ValidateRequiredText(
            request.Name,
            MaxNameLength,
            "INVALID_EXERCISE_NAME",
            "Vui lòng nhập tên bài tập.",
            $"Tên bài tập không được vượt quá {MaxNameLength} ký tự.");
        var setupGuide = ValidateRequiredText(
            request.SetupGuide,
            MaxSetupGuideLength,
            "INVALID_SETUP_GUIDE",
            "Vui lòng nhập hướng dẫn thực hiện bài tập.",
            $"Hướng dẫn thực hiện không được vượt quá {MaxSetupGuideLength} ký tự.");
        var primaryMuscle = ParseMuscleGroupOrThrow(request.PrimaryMuscle);
        var difficulty = ParseDifficultyOrThrow(request.Difficulty);
        var secondaryMuscles = ValidateAndNormalizeSecondaryMuscles(request.SecondaryMuscles, primaryMuscle);
        var contraindications = ValidateAndNormalizeContraindications(request.ContraindicationCodes);
        var videoUrl = NormalizeOptionalUrl(request.VideoUrl, "INVALID_VIDEO_URL", "Đường dẫn video không hợp lệ.");
        var thumbnailUrl = NormalizeOptionalUrl(request.ThumbnailUrl, "INVALID_THUMBNAIL_URL", "Đường dẫn ảnh thu nhỏ không hợp lệ.");

        var duplicateExists = await dbContext.Exercises
            .AsNoTracking()
            .AnyAsync(e => e.Code == code, ct);
        if (duplicateExists)
        {
            throw new DomainException(
                "EXERCISE_CODE_EXISTS",
                $"Mã bài tập '{code}' đã tồn tại trong hệ thống.",
                409);
        }

        GymEquipment? equipment = null;
        if (request.EquipmentId.HasValue)
        {
            equipment = await dbContext.GymEquipments
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == request.EquipmentId.Value, ct)
                ?? throw new DomainException("EQUIPMENT_NOT_FOUND", "Không tìm thấy thiết bị liên kết.", 404);
        }

        var nowUtc = VietnamTime.NowUtc;
        var exercise = new Exercise
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = name,
            EquipmentId = equipment?.Id,
            PrimaryMuscle = primaryMuscle,
            SecondaryMusclesJson = JsonSerializer.Serialize(secondaryMuscles, JsonOptions),
            Difficulty = difficulty,
            SetupGuide = setupGuide,
            VideoUrl = videoUrl,
            ThumbnailUrl = thumbnailUrl,
            IsActive = request.IsActive,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        foreach (var injuryCode in contraindications)
        {
            exercise.Contraindications.Add(new ExerciseContraindication
            {
                ExerciseId = exercise.Id,
                InjuryCode = injuryCode
            });
        }

        dbContext.Exercises.Add(exercise);
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            throw new DomainException(
                "EXERCISE_CODE_EXISTS",
                $"Mã bài tập '{code}' đã tồn tại trong hệ thống.",
                409,
                ex);
        }

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "EXERCISE_CREATED",
            entity: "Exercise",
            entityId: exercise.Id.ToString(),
            metadata: new
            {
                code = exercise.Code,
                name = exercise.Name,
                equipmentId = exercise.EquipmentId,
                primaryMuscle = exercise.PrimaryMuscle.ToString(),
                difficulty = exercise.Difficulty.ToString(),
                contraindications
            },
            ipAddress: ipAddress,
            ct: ct);

        exercise.Equipment = equipment;
        return await MapExerciseAsync(exercise, ct);
    }

    public async Task<ExerciseDto> UpdateExerciseAsync(
        Guid actorId,
        Guid id,
        UpdateExerciseRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var exercise = await dbContext.Exercises
            .Include(e => e.Equipment)
            .Include(e => e.Contraindications)
            .FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new DomainException("EXERCISE_NOT_FOUND", "Không tìm thấy bài tập.", 404);

        if (request.Name is not null)
        {
            exercise.Name = ValidateRequiredText(
                request.Name,
                MaxNameLength,
                "INVALID_EXERCISE_NAME",
                "Vui lòng nhập tên bài tập.",
                $"Tên bài tập không được vượt quá {MaxNameLength} ký tự.");
        }

        if (request.ClearEquipment)
        {
            exercise.EquipmentId = null;
            exercise.Equipment = null;
        }
        else if (request.EquipmentId.HasValue)
        {
            var equipment = await dbContext.GymEquipments
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == request.EquipmentId.Value, ct)
                ?? throw new DomainException("EQUIPMENT_NOT_FOUND", "Không tìm thấy thiết bị liên kết.", 404);
            exercise.EquipmentId = equipment.Id;
            exercise.Equipment = equipment;
        }

        if (!string.IsNullOrWhiteSpace(request.PrimaryMuscle))
        {
            exercise.PrimaryMuscle = ParseMuscleGroupOrThrow(request.PrimaryMuscle);
        }

        if (request.SecondaryMuscles is not null)
        {
            var secondaryMuscles = ValidateAndNormalizeSecondaryMuscles(
                request.SecondaryMuscles,
                exercise.PrimaryMuscle);
            exercise.SecondaryMusclesJson = JsonSerializer.Serialize(secondaryMuscles, JsonOptions);
        }

        if (!string.IsNullOrWhiteSpace(request.Difficulty))
        {
            exercise.Difficulty = ParseDifficultyOrThrow(request.Difficulty);
        }

        if (request.SetupGuide is not null)
        {
            exercise.SetupGuide = ValidateRequiredText(
                request.SetupGuide,
                MaxSetupGuideLength,
                "INVALID_SETUP_GUIDE",
                "Vui lòng nhập hướng dẫn thực hiện bài tập.",
                $"Hướng dẫn thực hiện không được vượt quá {MaxSetupGuideLength} ký tự.");
        }

        if (request.VideoUrl is not null)
        {
            exercise.VideoUrl = NormalizeOptionalUrl(
                request.VideoUrl,
                "INVALID_VIDEO_URL",
                "Đường dẫn video không hợp lệ.");
        }

        if (request.ThumbnailUrl is not null)
        {
            exercise.ThumbnailUrl = NormalizeOptionalUrl(
                request.ThumbnailUrl,
                "INVALID_THUMBNAIL_URL",
                "Đường dẫn ảnh thu nhỏ không hợp lệ.");
        }

        if (request.IsActive.HasValue)
        {
            exercise.IsActive = request.IsActive.Value;
        }

        List<string>? updatedContraindications = null;
        if (request.ContraindicationCodes is not null)
        {
            updatedContraindications = ValidateAndNormalizeContraindications(request.ContraindicationCodes);
            dbContext.ExerciseContraindications.RemoveRange(exercise.Contraindications);
            exercise.Contraindications.Clear();
            foreach (var injuryCode in updatedContraindications)
            {
                exercise.Contraindications.Add(new ExerciseContraindication
                {
                    ExerciseId = exercise.Id,
                    InjuryCode = injuryCode
                });
            }
        }

        exercise.UpdatedAt = VietnamTime.NowUtc;
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "EXERCISE_UPDATED",
            entity: "Exercise",
            entityId: exercise.Id.ToString(),
            metadata: new
            {
                code = exercise.Code,
                name = exercise.Name,
                equipmentId = exercise.EquipmentId,
                primaryMuscle = exercise.PrimaryMuscle.ToString(),
                difficulty = exercise.Difficulty.ToString(),
                isActive = exercise.IsActive,
                contraindicationsUpdated = updatedContraindications is not null
            },
            ipAddress: ipAddress,
            ct: ct);

        return await MapExerciseAsync(exercise, ct);
    }

    public async Task<ExerciseDto> UploadExerciseVideoAsync(
        Guid actorId,
        Guid exerciseId,
        string fileName,
        long fileSize,
        Stream content,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var exercise = await dbContext.Exercises
            .Include(e => e.Equipment)
            .Include(e => e.Contraindications)
            .FirstOrDefaultAsync(e => e.Id == exerciseId, ct)
            ?? throw new DomainException("EXERCISE_NOT_FOUND", "Không tìm thấy bài tập.", 404);

        if (fileSize <= 0)
        {
            throw new DomainException(
                "INVALID_VIDEO_FILE",
                "Tệp video tải lên bị rỗng hoặc không hợp lệ.",
                400);
        }

        if (fileSize > MediaUploadValidator.MaxExerciseVideoBytes)
        {
            throw new DomainException(
                "FILE_TOO_LARGE",
                "Dung lượng video vượt quá giới hạn cho phép (tối đa 15 MB).",
                413);
        }

        await using var buffer = new MemoryStream((int)Math.Min(fileSize, 1024 * 1024));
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
            if (totalBytesRead > MediaUploadValidator.MaxExerciseVideoBytes)
            {
                throw new DomainException(
                    "FILE_TOO_LARGE",
                    "Dung lượng video vượt quá giới hạn cho phép (tối đa 15 MB).",
                    413);
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }

        var headerLength = (int)Math.Min(buffer.Length, 16);
        var headerSpan = buffer.TryGetBuffer(out var segment)
            ? segment.AsSpan(0, headerLength)
            : buffer.ToArray().AsSpan(0, headerLength);

        var validated = MediaUploadValidator.ValidateExerciseVideo(
            fileName,
            totalBytesRead,
            headerSpan);

        var objectKey = $"exercises/{exercise.Id:N}/{Guid.NewGuid():N}{validated.Extension}";
        buffer.Position = 0;
        var storedKey = await fileStorage.UploadAsync(objectKey, buffer, validated.ContentType, ct);

        if (string.IsNullOrWhiteSpace(storedKey) || storedKey.Length > MaxUrlLength)
        {
            throw new DomainException(
                "INVALID_VIDEO_URL",
                "Đường dẫn lưu trữ video vượt quá giới hạn cho phép.",
                500);
        }

        // Lưu khóa đối tượng sạch trong DB để luôn tái ký URL đọc MinIO mới mỗi lần truy vấn.
        exercise.VideoUrl = storedKey;

        exercise.UpdatedAt = VietnamTime.NowUtc;
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "EXERCISE_VIDEO_UPLOADED",
            entity: "Exercise",
            entityId: exercise.Id.ToString(),
            metadata: new
            {
                code = exercise.Code,
                objectKey = storedKey,
                contentType = validated.ContentType,
                fileSizeBytes = totalBytesRead
            },
            ipAddress: ipAddress,
            ct: ct);

        return await MapExerciseAsync(exercise, ct);
    }

    public async Task<EquipmentExercisesResponseDto> GetExercisesByEquipmentCodeAsync(
        string code,
        Guid? memberId = null,
        CancellationToken ct = default)
    {
        var normalizedCode = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(normalizedCode))
        {
            throw new DomainException(
                "INVALID_EQUIPMENT_CODE",
                "Vui lòng nhập mã thiết bị cần tra cứu.",
                400);
        }

        var equipment = await dbContext.GymEquipments
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Code == normalizedCode, ct)
            ?? throw new DomainException(
                "EQUIPMENT_NOT_FOUND",
                $"Không tìm thấy thiết bị với mã '{normalizedCode}'.",
                404);

        var isDecommissioned = equipment.Status == GymEquipmentStatus.Decommissioned;
        var equipmentUnavailable = equipment.Status is
            GymEquipmentStatus.Maintenance or GymEquipmentStatus.Broken or GymEquipmentStatus.Decommissioned;

        var message = equipment.Status switch
        {
            GymEquipmentStatus.Decommissioned => "Thiết bị đã ngừng sử dụng.",
            GymEquipmentStatus.Broken => "Cảnh báo: Thiết bị đang hỏng, vui lòng không sử dụng.",
            GymEquipmentStatus.Maintenance => "Lưu ý: Thiết bị đang được bảo trì, vui lòng sử dụng thiết bị khác.",
            _ => null
        };

        var lookup = new EquipmentLookupDto(
            equipment.Id,
            equipment.Code,
            equipment.Name,
            equipment.Zone,
            equipment.Description,
            equipment.Status.ToString(),
            equipment.Status.ToVietnameseLabel(),
            isDecommissioned,
            message);

        if (isDecommissioned)
        {
            return new EquipmentExercisesResponseDto(
                Equipment: lookup,
                IsDecommissioned: true,
                EquipmentUnavailable: true,
                WarningMessage: message,
                Exercises: []);
        }

        var exercises = await dbContext.Exercises
            .AsNoTracking()
            .Include(e => e.Contraindications)
            .Where(e => e.EquipmentId == equipment.Id && e.IsActive)
            .OrderBy(e => e.Name)
            .ToListAsync(ct);

        var activeInjuryCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (memberId.HasValue)
        {
            var memberInjuries = await dbContext.MemberInjuries
                .AsNoTracking()
                .Where(i => i.MemberId == memberId.Value && i.IsActive)
                .Select(i => i.InjuryCode)
                .ToListAsync(ct);

            foreach (var injuryCode in memberInjuries)
            {
                activeInjuryCodes.Add(injuryCode.Trim().ToUpperInvariant());
            }
        }

        var items = new List<EquipmentExerciseItemDto>(exercises.Count);
        foreach (var exercise in exercises)
        {
            var contraindications = MapContraindications(exercise.Contraindications);
            var matchedInjuries = contraindications
                .Where(c => activeInjuryCodes.Contains(c.Code))
                .ToList();

            var signedVideoUrl = await StorageUrlResolver.ResolveMediaUrlAsync(
                fileStorage,
                exercise.VideoUrl,
                TimeSpan.FromHours(12),
                ct);
            var signedThumbnailUrl = await StorageUrlResolver.ResolveMediaUrlAsync(
                fileStorage,
                exercise.ThumbnailUrl,
                TimeSpan.FromHours(12),
                ct);

            items.Add(new EquipmentExerciseItemDto(
                Id: exercise.Id,
                Code: exercise.Code,
                Name: exercise.Name,
                PrimaryMuscle: exercise.PrimaryMuscle.ToString(),
                PrimaryMuscleLabel: exercise.PrimaryMuscle.ToVietnameseLabel(),
                SecondaryMuscles: DeserializeStringList(exercise.SecondaryMusclesJson),
                Difficulty: exercise.Difficulty.ToString(),
                DifficultyLabel: exercise.Difficulty.ToVietnameseLabel(),
                SetupGuide: exercise.SetupGuide,
                VideoUrl: signedVideoUrl,
                ThumbnailUrl: signedThumbnailUrl,
                Contraindications: contraindications,
                HasInjuryWarning: matchedInjuries.Count > 0,
                MatchedInjuries: matchedInjuries,
                EquipmentUnavailable: equipmentUnavailable));
        }

        return new EquipmentExercisesResponseDto(
            Equipment: lookup,
            IsDecommissioned: false,
            EquipmentUnavailable: equipmentUnavailable,
            WarningMessage: message,
            Exercises: items);
    }

    public async Task<IReadOnlyList<FoodItemDto>> ListFoodItemsAsync(
        bool? snackOnly = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var query = dbContext.FoodItems
            .AsNoTracking()
            .Where(f => f.IsActive);

        if (snackOnly == true)
        {
            query = query.Where(f => f.IsSnackAllowed);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim().ToLowerInvariant();
            query = query.Where(f =>
                f.Code.ToLower().Contains(keyword)
                || f.Name.ToLower().Contains(keyword)
                || f.ServingUnit.ToLower().Contains(keyword));
        }

        var items = await query
            .OrderBy(f => f.Name)
            .ToListAsync(ct);

        return items.Select(f => new FoodItemDto(
            f.Id,
            f.Code,
            f.Name,
            f.ServingUnit,
            f.Calories,
            f.ProteinG,
            f.CarbG,
            f.FatG,
            DeserializeStringList(f.MealTagsJson),
            f.IsSnackAllowed,
            f.IsActive,
            f.CreatedAt,
            string.IsNullOrWhiteSpace(f.ImageUrl)
                ? CoreCatalogSeeder.TryGetDefaultFoodImageUrl(f.Code)
                : f.ImageUrl)).ToList();
    }

    private static string NormalizeAndValidateCode(string? raw)
    {
        var normalized = (raw ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(normalized))
        {
            throw new DomainException(
                "INVALID_EXERCISE_CODE",
                "Vui lòng nhập mã bài tập.",
                400);
        }

        if (normalized.Length > MaxCodeLength)
        {
            throw new DomainException(
                "INVALID_EXERCISE_CODE",
                $"Mã bài tập không được vượt quá {MaxCodeLength} ký tự.",
                400);
        }

        if (!ValidCodeRegex().IsMatch(normalized))
        {
            throw new DomainException(
                "INVALID_EXERCISE_CODE",
                "Mã bài tập chỉ được chứa chữ cái không dấu, chữ số, dấu gạch ngang (-) hoặc gạch dưới (_), không có khoảng trắng.",
                400);
        }

        return normalized;
    }

    private static MuscleGroup ParseMuscleGroupOrThrow(string? raw)
    {
        if (!ExerciseLabels.TryParseMuscleGroup(raw, out var muscleGroup))
        {
            throw new DomainException(
                "INVALID_MUSCLE_GROUP",
                "Nhóm cơ chính không hợp lệ.",
                400);
        }

        return muscleGroup;
    }

    private static ExerciseDifficulty ParseDifficultyOrThrow(string? raw)
    {
        if (!ExerciseLabels.TryParseDifficulty(raw, out var difficulty))
        {
            throw new DomainException(
                "INVALID_EXERCISE_DIFFICULTY",
                "Độ khó bài tập không hợp lệ. Chỉ chấp nhận: Cơ bản (Beginner), Trung cấp (Intermediate), Nâng cao (Advanced).",
                400);
        }

        return difficulty;
    }

    private static List<string> ValidateAndNormalizeSecondaryMuscles(
        IReadOnlyList<string>? rawList,
        MuscleGroup primaryMuscle)
    {
        if (rawList is null || rawList.Count == 0)
        {
            return [];
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in rawList)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            if (!ExerciseLabels.TryParseMuscleGroup(raw, out var parsed))
            {
                throw new DomainException(
                    "INVALID_MUSCLE_GROUP",
                    $"Nhóm cơ phụ '{raw.Trim()}' không hợp lệ.",
                    400);
            }

            if (parsed == primaryMuscle)
            {
                continue;
            }

            var canonical = parsed.ToString();
            if (seen.Add(canonical))
            {
                result.Add(canonical);
            }
        }

        return result;
    }

    private static List<string> ValidateAndNormalizeContraindications(IReadOnlyList<string>? rawCodes)
    {
        if (rawCodes is null || rawCodes.Count == 0)
        {
            return [];
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in rawCodes)
        {
            var trimmed = (raw ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            if (!InjuryCatalog.IsValid(trimmed))
            {
                throw new DomainException(
                    "INVALID_INJURY_CODE",
                    $"Mã chấn thương chống chỉ định '{trimmed}' không nằm trong danh mục chuẩn.",
                    400);
            }

            var canonical = trimmed.ToUpperInvariant();
            if (seen.Add(canonical))
            {
                result.Add(canonical);
            }
        }

        return result;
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

    private static string? NormalizeOptionalUrl(string? raw, string errorCode, string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > MaxUrlLength)
        {
            throw new DomainException(errorCode, $"{errorMessage} Tối đa {MaxUrlLength} ký tự.", 400);
        }

        return trimmed;
    }

    private static IReadOnlyList<string> DeserializeStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            var items = JsonSerializer.Deserialize<List<string>>(json, JsonOptions);
            return items ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static IReadOnlyList<ExerciseContraindicationDto> MapContraindications(
        ICollection<ExerciseContraindication> contraindications) =>
        contraindications
            .OrderBy(c => c.InjuryCode, StringComparer.OrdinalIgnoreCase)
            .Select(c =>
            {
                var canonical = c.InjuryCode.Trim().ToUpperInvariant();
                return new ExerciseContraindicationDto(canonical, InjuryCatalog.GetLabelVi(canonical));
            })
            .ToList();

    private async Task<ExerciseDto> MapExerciseAsync(Exercise entity, CancellationToken ct)
    {
        var videoUrl = await StorageUrlResolver.ResolveMediaUrlAsync(
            fileStorage,
            entity.VideoUrl,
            TimeSpan.FromHours(12),
            ct);
        var thumbnailUrl = await StorageUrlResolver.ResolveMediaUrlAsync(
            fileStorage,
            entity.ThumbnailUrl,
            TimeSpan.FromHours(12),
            ct);

        return new ExerciseDto(
            Id: entity.Id,
            Code: entity.Code,
            Name: entity.Name,
            EquipmentId: entity.EquipmentId,
            EquipmentCode: entity.Equipment?.Code,
            EquipmentName: entity.Equipment?.Name,
            EquipmentStatus: entity.Equipment?.Status.ToString(),
            EquipmentStatusLabel: entity.Equipment?.Status.ToVietnameseLabel(),
            PrimaryMuscle: entity.PrimaryMuscle.ToString(),
            PrimaryMuscleLabel: entity.PrimaryMuscle.ToVietnameseLabel(),
            SecondaryMuscles: DeserializeStringList(entity.SecondaryMusclesJson),
            Difficulty: entity.Difficulty.ToString(),
            DifficultyLabel: entity.Difficulty.ToVietnameseLabel(),
            SetupGuide: entity.SetupGuide,
            VideoUrl: videoUrl,
            ThumbnailUrl: thumbnailUrl,
            IsActive: entity.IsActive,
            Contraindications: MapContraindications(entity.Contraindications),
            CreatedAt: entity.CreatedAt,
            UpdatedAt: entity.UpdatedAt);
    }
}
