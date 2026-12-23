using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Equipment;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class ExerciseLibraryAndSeedTests
{
    private sealed class FakeFileStorage : IFileStorage
    {
        public string? LastObjectKey { get; private set; }
        public string? LastContentType { get; private set; }
        public long LastLength { get; private set; }

        public Task<string> UploadAsync(
            string objectKey,
            Stream content,
            string contentType,
            CancellationToken ct = default)
        {
            LastObjectKey = objectKey;
            LastContentType = contentType;
            LastLength = content.Length;
            return Task.FromResult(objectKey);
        }

        public Task<string> GetUrlAsync(
            string objectKey,
            TimeSpan? expiry = null,
            CancellationToken ct = default) =>
            Task.FromResult($"https://cdn.smartfitness.local/{objectKey}");

        public Task DeleteAsync(string objectKey, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"exercise_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static async Task<User> SeedUserAsync(
        SmartFitnessDbContext db,
        UserRole role,
        string email)
    {
        var nowUtc = VietnamTime.NowUtc;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            FullName = role == UserRole.Admin ? "Quản trị viên Test" : "Hội viên Test",
            PasswordHash = "hash",
            Role = role,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static byte[] CreateValidMp4Header() =>
        [0x00, 0x00, 0x00, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2', 0x00, 0x00, 0x00, 0x00];

    private static byte[] CreateValidWebmHeader() =>
        [0x1A, 0x45, 0xDF, 0xA3, 0x9F, 0x42, 0x86, 0x81, 0x01, 0x42, 0xF7, 0x81, 0x01, 0x42, 0xF2, 0x81];

    [Fact]
    public void MediaUploadValidator_ValidMp4AndWebm_Accepted()
    {
        var mp4 = MediaUploadValidator.ValidateExerciseVideo(
            "squat-guide.MP4",
            1024,
            CreateValidMp4Header());
        Assert.Equal(".mp4", mp4.Extension);
        Assert.Equal("video/mp4", mp4.ContentType);

        var webm = MediaUploadValidator.ValidateExerciseVideo(
            "bench-guide.webm",
            2048,
            CreateValidWebmHeader());
        Assert.Equal(".webm", webm.Extension);
        Assert.Equal("video/webm", webm.ContentType);
    }

    [Fact]
    public void MediaUploadValidator_InvalidExtension_Throws400()
    {
        var ex = Assert.Throws<DomainException>(() =>
            MediaUploadValidator.ValidateExerciseVideo("malware.exe", 512, CreateValidMp4Header()));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_VIDEO_FILE", ex.Code);
    }

    [Fact]
    public void MediaUploadValidator_Mp4WithBogusMagicBytes_Throws400()
    {
        byte[] bogus = [(byte)'M', (byte)'Z', 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00];
        var ex = Assert.Throws<DomainException>(() =>
            MediaUploadValidator.ValidateExerciseVideo("fake.mp4", bogus.Length, bogus));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_VIDEO_FILE", ex.Code);
    }

    [Fact]
    public void MediaUploadValidator_Oversized15MbPlus1_Throws413()
    {
        var ex = Assert.Throws<DomainException>(() =>
            MediaUploadValidator.ValidateExerciseVideo(
                "huge.mp4",
                MediaUploadValidator.MaxExerciseVideoBytes + 1,
                CreateValidMp4Header()));

        Assert.Equal(413, ex.StatusCode);
        Assert.Equal("FILE_TOO_LARGE", ex.Code);
    }

    [Fact]
    public void MediaUploadValidator_ZeroBytes_Throws400()
    {
        var ex = Assert.Throws<DomainException>(() =>
            MediaUploadValidator.ValidateExerciseVideo("empty.mp4", 0, []));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_VIDEO_FILE", ex.Code);
    }

    [Fact]
    public async Task CreateExerciseAsync_RejectsInvalidInjuryCode400_AndDuplicateCode409()
    {
        await using var db = CreateDbContext();
        var admin = await SeedUserAsync(db, UserRole.Admin, "admin-ex@test.local");
        var storage = new FakeFileStorage();
        var service = new ExerciseLibraryService(db, storage, new EventLogService(db));

        var invalidInjuryEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.CreateExerciseAsync(
                admin.Id,
                new CreateExerciseRequest(
                    Code: "EX-TEST-01",
                    Name: "Bài test chấn thương",
                    EquipmentId: null,
                    PrimaryMuscle: "Legs",
                    SecondaryMuscles: ["Core"],
                    Difficulty: "Beginner",
                    SetupGuide: "Hướng dẫn mẫu tiếng Việt.",
                    ContraindicationCodes: ["UNKNOWN_INJURY"])));

        Assert.Equal(400, invalidInjuryEx.StatusCode);
        Assert.Equal("INVALID_INJURY_CODE", invalidInjuryEx.Code);

        var created = await service.CreateExerciseAsync(
            admin.Id,
            new CreateExerciseRequest(
                Code: "  ex-test-01 ",
                Name: "Squat kiểm thử",
                EquipmentId: null,
                PrimaryMuscle: "Legs",
                SecondaryMuscles: ["Core", "Legs"],
                Difficulty: "Beginner",
                SetupGuide: "Giữ lưng thẳng, gồng core trước khi hạ hông.",
                ContraindicationCodes: [InjuryCatalog.KneeInjury, InjuryCatalog.LowerBack]),
            "127.0.0.1");

        Assert.Equal("EX-TEST-01", created.Code);
        Assert.Equal("Chân", created.PrimaryMuscleLabel);
        Assert.Equal("Cơ bản", created.DifficultyLabel);
        Assert.Single(created.SecondaryMuscles); // Không lặp lại PrimaryMuscle
        Assert.Equal(2, created.Contraindications.Count);

        var duplicateEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.CreateExerciseAsync(
                admin.Id,
                new CreateExerciseRequest(
                    Code: "ex-test-01",
                    Name: "Trùng mã",
                    EquipmentId: null,
                    PrimaryMuscle: "Chest",
                    SecondaryMuscles: null,
                    Difficulty: "Beginner",
                    SetupGuide: "Mô tả mẫu.")));

        Assert.Equal(409, duplicateEx.StatusCode);
        Assert.Equal("EXERCISE_CODE_EXISTS", duplicateEx.Code);

        var eventLog = await db.EventLogs.SingleAsync();
        Assert.Equal("EXERCISE_CREATED", eventLog.Action);
    }

    [Fact]
    public async Task UploadExerciseVideoAsync_UploadsValidVideo_UpdatesUrl_AndWritesEventLog()
    {
        await using var db = CreateDbContext();
        var admin = await SeedUserAsync(db, UserRole.Admin, "admin-vid@test.local");
        var storage = new FakeFileStorage();
        var service = new ExerciseLibraryService(db, storage, new EventLogService(db));

        var ex = await service.CreateExerciseAsync(
            admin.Id,
            new CreateExerciseRequest(
                Code: "EX-VID-01",
                Name: "Đẩy ngực kiểm thử video",
                EquipmentId: null,
                PrimaryMuscle: "Chest",
                SecondaryMuscles: null,
                Difficulty: "Beginner",
                SetupGuide: "Hạ chậm, đẩy dứt khoát."));

        var payload = CreateValidMp4Header();
        await using var stream = new MemoryStream(payload);
        var updated = await service.UploadExerciseVideoAsync(
            admin.Id,
            ex.Id,
            "chest-demo.mp4",
            payload.Length,
            stream,
            "10.0.0.5");

        Assert.NotNull(updated.VideoUrl);
        Assert.StartsWith("https://cdn.smartfitness.local/exercises/", updated.VideoUrl);
        Assert.Equal("video/mp4", storage.LastContentType);
        Assert.Equal(payload.Length, storage.LastLength);

        var uploadLog = await db.EventLogs.SingleAsync(l => l.Action == "EXERCISE_VIDEO_UPLOADED");
        Assert.Equal(ex.Id.ToString(), uploadLog.EntityId);
    }

    [Fact]
    public async Task GetExercisesByEquipmentCodeAsync_HighlightsMemberInjuries_AndHandlesDecommissionedAndMaintenance()
    {
        await using var db = CreateDbContext();
        await CoreCatalogSeeder.SeedAsync(db);

        var member = await SeedUserAsync(db, UserRole.Member, "member-knee@test.local");
        var nowUtc = VietnamTime.NowUtc;
        db.MemberInjuries.Add(new MemberInjury
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            InjuryCode = InjuryCatalog.KneeInjury,
            Severity = InjurySeverity.Moderate,
            Note = "Đau gối phải khi xuống sâu",
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        });
        await db.SaveChangesAsync();

        var service = new ExerciseLibraryService(db, new FakeFileStorage(), new EventLogService(db));

        // 1. Squat Rack: Squat có cảnh báo KNEE_INJURY, Overhead Press không bị cảnh báo
        var rackResult = await service.GetExercisesByEquipmentCodeAsync("eq-rack-01", member.Id);
        Assert.False(rackResult.IsDecommissioned);
        Assert.False(rackResult.EquipmentUnavailable);

        var squat = Assert.Single(rackResult.Exercises, e => e.Code == "EX-BB-SQUAT");
        Assert.True(squat.HasInjuryWarning);
        var matched = Assert.Single(squat.MatchedInjuries);
        Assert.Equal(InjuryCatalog.KneeInjury, matched.Code);
        Assert.Equal("Chấn thương đầu gối", matched.LabelVi);

        var ohp = Assert.Single(rackResult.Exercises, e => e.Code == "EX-BB-OHP");
        Assert.False(ohp.HasInjuryWarning);
        Assert.Empty(ohp.MatchedInjuries);

        // 2. Decommissioned: trả về rỗng và IsDecommissioned = true
        var oldMillResult = await service.GetExercisesByEquipmentCodeAsync("EQ-OLDMILL-01", member.Id);
        Assert.True(oldMillResult.IsDecommissioned);
        Assert.True(oldMillResult.EquipmentUnavailable);
        Assert.Equal("Thiết bị đã ngừng sử dụng.", oldMillResult.WarningMessage);
        Assert.Empty(oldMillResult.Exercises);

        // 3. Maintenance: gắn cờ EquipmentUnavailable = true và cảnh báo bảo trì
        var shoulderPressResult = await service.GetExercisesByEquipmentCodeAsync("EQ-SHPRESS-01", member.Id);
        Assert.False(shoulderPressResult.IsDecommissioned);
        Assert.True(shoulderPressResult.EquipmentUnavailable);
        Assert.Contains("bảo trì", shoulderPressResult.WarningMessage);
        Assert.NotEmpty(shoulderPressResult.Exercises);
        Assert.All(shoulderPressResult.Exercises, e => Assert.True(e.EquipmentUnavailable));
    }

    [Fact]
    public async Task CoreCatalogSeeder_RunTwice_IsIdempotentWithExactCounts()
    {
        await using var db = CreateDbContext();

        await CoreCatalogSeeder.SeedAsync(db);
        await CoreCatalogSeeder.SeedAsync(db);

        var equipment = await db.GymEquipments.ToListAsync();
        Assert.Equal(14, equipment.Count);
        Assert.Equal(14, equipment.Select(e => e.Code).Distinct().Count());
        Assert.Contains(equipment, e => e.Status == GymEquipmentStatus.Available);
        Assert.Contains(equipment, e => e.Status == GymEquipmentStatus.Maintenance);
        Assert.Contains(equipment, e => e.Status == GymEquipmentStatus.Broken);
        Assert.Contains(equipment, e => e.Status == GymEquipmentStatus.Decommissioned);
        Assert.Equal(11, equipment.Count(e => e.Status == GymEquipmentStatus.Available));

        var exercises = await db.Exercises.Include(e => e.Contraindications).ToListAsync();
        Assert.Equal(35, exercises.Count);
        Assert.Equal(35, exercises.Select(e => e.Code).Distinct().Count());
        Assert.Equal(8, exercises.Select(e => e.PrimaryMuscle).Distinct().Count());
        Assert.All(exercises, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.SetupGuide));
            Assert.All(e.Contraindications, c => Assert.True(InjuryCatalog.IsValid(c.InjuryCode)));
            Assert.Equal(CoreCatalogSeeder.GetDefaultVideoUrl(e.Code), e.VideoUrl);
            Assert.Equal(CoreCatalogSeeder.GetDefaultThumbnailUrl(e.Code), e.ThumbnailUrl);
        });

        var foods = await db.FoodItems.ToListAsync();
        Assert.Equal(24, foods.Count);
        Assert.Equal(24, foods.Select(f => f.Code).Distinct().Count());
        Assert.All(foods, f =>
        {
            Assert.False(string.IsNullOrWhiteSpace(f.Name));
            Assert.Equal(CoreCatalogSeeder.GetDefaultFoodImageUrl(f.Code), f.ImageUrl);
        });
    }

    [Fact]
    public async Task CoreCatalogSeeder_BackfillsNullMedia_WithoutOverwritingCustomAdminVideo()
    {
        await using var db = CreateDbContext();
        await CoreCatalogSeeder.SeedAsync(db);

        var squat = await db.Exercises.SingleAsync(e => e.Code == "EX-BB-SQUAT");
        var bench = await db.Exercises.SingleAsync(e => e.Code == "EX-BB-BENCH");
        const string customAdminUrl = "https://cdn.custom/video.mp4";
        const string customAdminThumb = "https://cdn.custom/thumb.jpg";

        squat.VideoUrl = null;
        squat.ThumbnailUrl = null;
        bench.VideoUrl = customAdminUrl;
        bench.ThumbnailUrl = customAdminThumb;
        await db.SaveChangesAsync();

        await CoreCatalogSeeder.SeedAsync(db);

        var reloadedSquat = await db.Exercises.SingleAsync(e => e.Code == "EX-BB-SQUAT");
        var reloadedBench = await db.Exercises.SingleAsync(e => e.Code == "EX-BB-BENCH");

        Assert.Equal(CoreCatalogSeeder.GetDefaultVideoUrl("EX-BB-SQUAT"), reloadedSquat.VideoUrl);
        Assert.Equal(CoreCatalogSeeder.GetDefaultThumbnailUrl("EX-BB-SQUAT"), reloadedSquat.ThumbnailUrl);
        Assert.Equal(customAdminUrl, reloadedBench.VideoUrl);
        Assert.Equal(customAdminThumb, reloadedBench.ThumbnailUrl);
    }

    [Fact]
    public async Task ListFoodItemsAsync_SnackOnlyTrue_ReturnsOnlySnackAllowedItems()
    {
        await using var db = CreateDbContext();
        await CoreCatalogSeeder.SeedAsync(db);
        var service = new ExerciseLibraryService(db, new FakeFileStorage(), new EventLogService(db));

        var allFoods = await service.ListFoodItemsAsync();
        Assert.Equal(24, allFoods.Count);

        var snacks = await service.ListFoodItemsAsync(snackOnly: true);
        Assert.NotEmpty(snacks);
        Assert.True(snacks.Count < allFoods.Count);
        Assert.All(snacks, f => Assert.True(f.IsSnackAllowed));
    }
}
