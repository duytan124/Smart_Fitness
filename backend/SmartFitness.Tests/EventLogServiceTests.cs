using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class EventLogServiceTests
{
    [Fact]
    public async Task LogAsync_PersistsEventLogWithSanitizedMetadata()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"smart-fitness-eventlog-{Guid.NewGuid()}")
            .Options;

        await using var dbContext = new SmartFitnessDbContext(options);
        var service = new EventLogService(dbContext);
        var actorId = Guid.NewGuid();

        await service.LogAsync(
            actorId: actorId,
            actorRole: "Admin",
            action: "USER_LOGIN_FAILED",
            entity: "User",
            entityId: actorId.ToString(),
            metadata: new
            {
                Email = "admin@smartfitness.vn",
                Password = "raw-password-never-log",
                RefreshToken = "refresh-token-never-log",
                FaceVector = new[] { 0.5, 0.9 },
                Reason = "Sai mật khẩu"
            },
            ipAddress: "127.0.0.1");

        var saved = await dbContext.EventLogs.SingleAsync();

        Assert.Equal(actorId, saved.ActorId);
        Assert.Equal("Admin", saved.ActorRole);
        Assert.Equal("USER_LOGIN_FAILED", saved.Action);
        Assert.Equal("User", saved.Entity);
        Assert.Equal(actorId.ToString(), saved.EntityId);
        Assert.Equal("127.0.0.1", saved.IpAddress);
        Assert.Equal(TimeSpan.Zero, saved.CreatedAt.Offset);

        Assert.DoesNotContain("raw-password-never-log", saved.MetadataJson);
        Assert.DoesNotContain("refresh-token-never-log", saved.MetadataJson);

        using var doc = JsonDocument.Parse(saved.MetadataJson);
        var root = doc.RootElement;
        Assert.Equal("admin@smartfitness.vn", root.GetProperty("email").GetString());
        Assert.Equal("Sai mật khẩu", root.GetProperty("reason").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("password").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("refreshToken").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("faceVector").GetString());
    }
}
