using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Equipment;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class EquipmentServiceTests
{
    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"equipment_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static EquipmentService CreateService(SmartFitnessDbContext db) =>
        new(db, new EventLogService(db));

    private static async Task<User> SeedAdminAsync(SmartFitnessDbContext db)
    {
        var nowUtc = VietnamTime.NowUtc;
        var admin = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin-eq@test.local",
            Phone = "0909123456",
            FullName = "Quản Trị Thiết Bị",
            PasswordHash = "hash",
            Role = UserRole.Admin,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        return admin;
    }

    [Fact]
    public void EquipmentStatus_StrictlyHasFourStatesWithVietnameseLabels()
    {
        var values = Enum.GetValues<GymEquipmentStatus>();
        Assert.Equal(4, values.Length);
        Assert.Contains(GymEquipmentStatus.Available, values);
        Assert.Contains(GymEquipmentStatus.Maintenance, values);
        Assert.Contains(GymEquipmentStatus.Broken, values);
        Assert.Contains(GymEquipmentStatus.Decommissioned, values);

        Assert.Equal("Sẵn sàng", GymEquipmentStatus.Available.ToVietnameseLabel());
        Assert.Equal("Đang bảo trì", GymEquipmentStatus.Maintenance.ToVietnameseLabel());
        Assert.Equal("Hỏng", GymEquipmentStatus.Broken.ToVietnameseLabel());
        Assert.Equal("Ngừng sử dụng", GymEquipmentStatus.Decommissioned.ToVietnameseLabel());

        Assert.False(EquipmentLabels.TryParseStatus("Busy", out _));
        Assert.False(EquipmentLabels.TryParseStatus("0", out _));
        Assert.True(EquipmentLabels.TryParseStatus("maintenance", out var parsed));
        Assert.Equal(GymEquipmentStatus.Maintenance, parsed);
    }

    [Fact]
    public async Task CreateAsync_NormalizesCodeUppercase_DefaultsAvailable_LogsEvent_RejectsDuplicate409()
    {
        await using var db = CreateDbContext();
        var admin = await SeedAdminAsync(db);
        var service = CreateService(db);

        var created = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("  tm-01_a  ", "Máy chạy bộ Technogym", "Khu Cardio", "Tầng 1"),
            "127.0.0.1");

        Assert.Equal("TM-01_A", created.Code);
        Assert.Equal("Máy chạy bộ Technogym", created.Name);
        Assert.Equal("Khu Cardio", created.Zone);
        Assert.Equal("Tầng 1", created.Description);
        Assert.Equal(nameof(GymEquipmentStatus.Available), created.Status);
        Assert.Equal("Sẵn sàng", created.StatusLabel);

        var eventLog = await db.EventLogs.SingleAsync();
        Assert.Equal("EQUIPMENT_CREATED", eventLog.Action);
        Assert.Equal("GymEquipment", eventLog.Entity);
        Assert.Equal(created.Id.ToString(), eventLog.EntityId);
        Assert.Equal(admin.Id, eventLog.ActorId);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.CreateAsync(
                admin.Id,
                new CreateEquipmentRequest("tm-01_a", "Trùng mã", "Khu Cardio", null),
                "127.0.0.1"));

        Assert.Equal(409, ex.StatusCode);
        Assert.Equal("EQUIPMENT_CODE_EXISTS", ex.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("TM 01")]
    [InlineData("TM@01")]
    [InlineData("MÁY-01")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ1234567")]
    public async Task CreateAsync_InvalidCode_Throws400(string invalidCode)
    {
        await using var db = CreateDbContext();
        var admin = await SeedAdminAsync(db);
        var service = CreateService(db);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.CreateAsync(
                admin.Id,
                new CreateEquipmentRequest(invalidCode, "Máy test", "Khu A", null)));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_EQUIPMENT_CODE", ex.Code);
    }

    [Fact]
    public async Task RecordMaintenanceAsync_CreatesLogAndUpdatesStatusAndWritesEventLog()
    {
        await using var db = CreateDbContext();
        var admin = await SeedAdminAsync(db);
        var service = CreateService(db);

        var eq = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("sq-01", "Khung Squat Rack", "Khu Tạ nặng", null));

        var log = await service.RecordMaintenanceAsync(
            admin.Id,
            eq.Id,
            new RecordMaintenanceRequest("Maintenance", "Thay cáp kéo và kiểm tra chốt an toàn"),
            "10.0.0.1");

        Assert.Equal(eq.Id, log.EquipmentId);
        Assert.Equal("Available", log.StatusBefore);
        Assert.Equal("Sẵn sàng", log.StatusBeforeLabel);
        Assert.Equal("Maintenance", log.StatusAfter);
        Assert.Equal("Đang bảo trì", log.StatusAfterLabel);
        Assert.Equal("Thay cáp kéo và kiểm tra chốt an toàn", log.Note);
        Assert.Equal(admin.Id, log.ActorId);
        Assert.Equal("Quản Trị Thiết Bị", log.ActorName);

        var reloaded = await db.GymEquipments.SingleAsync(x => x.Id == eq.Id);
        Assert.Equal(GymEquipmentStatus.Maintenance, reloaded.Status);

        var maintenanceEvent = await db.EventLogs
            .SingleAsync(x => x.Action == "EQUIPMENT_MAINTENANCE_RECORDED");
        Assert.Equal(eq.Id.ToString(), maintenanceEvent.EntityId);
        Assert.Contains("Maintenance", maintenanceEvent.MetadataJson);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RecordMaintenanceAsync_EmptyNote_Throws400(string note)
    {
        await using var db = CreateDbContext();
        var admin = await SeedAdminAsync(db);
        var service = CreateService(db);

        var eq = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("BP-01", "Ghế đẩy ngực", "Khu Ngực", null));

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.RecordMaintenanceAsync(
                admin.Id,
                eq.Id,
                new RecordMaintenanceRequest("Broken", note)));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("MAINTENANCE_NOTE_REQUIRED", ex.Code);
    }

    [Fact]
    public async Task RecordMaintenanceAsync_RejectsNonExistentBusyStatus400()
    {
        await using var db = CreateDbContext();
        var admin = await SeedAdminAsync(db);
        var service = CreateService(db);

        var eq = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("BK-01", "Xe đạp tập", "Khu Cardio", null));

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.RecordMaintenanceAsync(
                admin.Id,
                eq.Id,
                new RecordMaintenanceRequest("Busy", "Đang có người dùng")));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_EQUIPMENT_STATUS", ex.Code);
    }

    [Fact]
    public async Task UpdateAsync_RequiresNoteWhenChangingStatus_AndUpdatesFieldsCleanly()
    {
        await using var db = CreateDbContext();
        var admin = await SeedAdminAsync(db);
        var service = CreateService(db);

        var eq = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("LP-01", "Leg Press cũ", "Khu Chân", "Mô tả ban đầu"));

        var updatedInfo = await service.UpdateAsync(
            admin.Id,
            eq.Id,
            new UpdateEquipmentRequest("Leg Press 45 độ", "Khu Chân VIP", "Đã vệ sinh"));

        Assert.Equal("Leg Press 45 độ", updatedInfo.Name);
        Assert.Equal("Khu Chân VIP", updatedInfo.Zone);
        Assert.Equal("Đã vệ sinh", updatedInfo.Description);
        Assert.Equal("Available", updatedInfo.Status);
        Assert.Empty(await service.ListMaintenanceLogsAsync(eq.Id));

        var missingNoteEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.UpdateAsync(
                admin.Id,
                eq.Id,
                new UpdateEquipmentRequest(null, null, null, Status: "Broken", Note: "  ")));

        Assert.Equal(400, missingNoteEx.StatusCode);
        Assert.Equal("MAINTENANCE_NOTE_REQUIRED", missingNoteEx.Code);

        var changed = await service.UpdateAsync(
            admin.Id,
            eq.Id,
            new UpdateEquipmentRequest(null, null, null, Status: "Broken", Note: "Gãy chốt giữ đĩa tạ"));

        Assert.Equal("Broken", changed.Status);
        var logs = await service.ListMaintenanceLogsAsync(eq.Id);
        var single = Assert.Single(logs);
        Assert.Equal("Available", single.StatusBefore);
        Assert.Equal("Broken", single.StatusAfter);
        Assert.Equal("Gãy chốt giữ đĩa tạ", single.Note);
    }

    [Fact]
    public async Task Decommissioned_SetsIsDecommissionedTrueOnLookup_PreservesHistory_AndNoPii()
    {
        await using var db = CreateDbContext();
        var admin = await SeedAdminAsync(db);
        var service = CreateService(db);

        var eq = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("ROW-02", "Máy chèo thuyền Concept2", "Khu Functional", "Khu A"));

        await service.RecordMaintenanceAsync(
            admin.Id,
            eq.Id,
            new RecordMaintenanceRequest("Maintenance", "Bảo dưỡng xích truyền động"));

        await service.RecordMaintenanceAsync(
            admin.Id,
            eq.Id,
            new RecordMaintenanceRequest("Broken", "Hỏng đồng hồ hiển thị"));

        await service.RecordMaintenanceAsync(
            admin.Id,
            eq.Id,
            new RecordMaintenanceRequest("Decommissioned", "Thanh lý thiết bị quá hạn sử dụng"));

        var lookup = await service.LookupByCodeAsync("  row-02 ");
        Assert.True(lookup.IsDecommissioned);
        Assert.Equal("Decommissioned", lookup.Status);
        Assert.Equal("Ngừng sử dụng", lookup.StatusLabel);
        Assert.Equal("Thiết bị đã ngừng sử dụng.", lookup.Message);

        // Xác nhận payload tra cứu QR tuyệt đối không chứa PII của người quản trị hay người dùng
        var json = JsonSerializer.Serialize(lookup, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        using var doc = JsonDocument.Parse(json);
        var propNames = doc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.DoesNotContain("actorId", propNames);
        Assert.DoesNotContain("actorName", propNames);
        Assert.DoesNotContain("email", propNames);
        Assert.DoesNotContain("phone", propNames);
        Assert.DoesNotContain("passwordHash", propNames);
        Assert.DoesNotContain("userId", propNames);
        Assert.DoesNotContain(admin.Email!, json);
        Assert.DoesNotContain(admin.Phone!, json);
        Assert.DoesNotContain(admin.FullName, json);

        // Toàn bộ lịch sử bảo trì vẫn được giữ nguyên sau khi ngừng sử dụng (BR-04)
        var history = await service.ListMaintenanceLogsAsync(eq.Id);
        Assert.Equal(3, history.Count);
        Assert.Equal("Decommissioned", history[0].StatusAfter);
        Assert.Equal("Broken", history[1].StatusAfter);
        Assert.Equal("Maintenance", history[2].StatusAfter);
    }

    [Fact]
    public async Task LookupByCodeAsync_ReturnsWarningsAnd404ForUnknown()
    {
        await using var db = CreateDbContext();
        var admin = await SeedAdminAsync(db);
        var service = CreateService(db);

        var eq = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("ELP-01", "Máy đi bộ trên không", "Khu Cardio", null));

        var avail = await service.LookupByCodeAsync("ELP-01");
        Assert.False(avail.IsDecommissioned);
        Assert.Null(avail.Message);

        await service.RecordMaintenanceAsync(
            admin.Id,
            eq.Id,
            new RecordMaintenanceRequest("Maintenance", "Tra dầu trục"));
        var maint = await service.LookupByCodeAsync("elp-01");
        Assert.False(maint.IsDecommissioned);
        Assert.Contains("bảo trì", maint.Message);

        await service.RecordMaintenanceAsync(
            admin.Id,
            eq.Id,
            new RecordMaintenanceRequest("Broken", "Đứt dây curoa"));
        var broken = await service.LookupByCodeAsync("ELP-01");
        Assert.False(broken.IsDecommissioned);
        Assert.Contains("hỏng", broken.Message);

        var notFound = await Assert.ThrowsAsync<DomainException>(() =>
            service.LookupByCodeAsync("KHONG-TON-TAI"));
        Assert.Equal(404, notFound.StatusCode);
    }

    [Fact]
    public async Task ListAsync_FiltersByStatusZoneAndSearch()
    {
        await using var db = CreateDbContext();
        var admin = await SeedAdminAsync(db);
        var service = CreateService(db);

        var tm = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("TM-01", "Máy chạy bộ Life Fitness", "Khu Cardio", "Gần cửa sổ"));
        var bk = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("BK-01", "Xe đạp Spinning", "Khu Cardio", "Dãy B"));
        var sq = await service.CreateAsync(
            admin.Id,
            new CreateEquipmentRequest("SQ-01", "Khung Squat Olympic", "Khu Tạ nặng", "Khu sàn cao su"));

        await service.RecordMaintenanceAsync(
            admin.Id,
            bk.Id,
            new RecordMaintenanceRequest("Maintenance", "Siết ốc bàn đạp"));
        await service.RecordMaintenanceAsync(
            admin.Id,
            sq.Id,
            new RecordMaintenanceRequest("Broken", "Thanh đòn cong"));

        var available = await service.ListAsync(status: GymEquipmentStatus.Available);
        Assert.Single(available);
        Assert.Equal(tm.Code, available[0].Code);

        var cardio = await service.ListAsync(zone: "cardio");
        Assert.Equal(2, cardio.Count);

        var bySearch = await service.ListAsync(search: "spinning");
        Assert.Single(bySearch);
        Assert.Equal(bk.Code, bySearch[0].Code);

        var combined = await service.ListAsync(
            status: GymEquipmentStatus.Maintenance,
            zone: "Khu Cardio",
            search: "BK-01");
        Assert.Single(combined);
        Assert.Equal(bk.Id, combined[0].Id);
    }
}
