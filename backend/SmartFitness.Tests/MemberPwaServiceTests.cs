using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Pwa;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.BackgroundJobs;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class MemberPwaServiceTests
{
    private sealed class CapturingWebPushClient : IWebPushClient
    {
        public string? VapidPublicKey => "BTestVapidPublicKey";
        public List<(Guid UserId, string Title, string Body)> Sent { get; } = [];

        public Task SendAsync(
            PushSubscriptionRecord subscription,
            string title,
            string body,
            string? deepLink,
            CancellationToken ct = default)
        {
            Sent.Add((subscription.UserId, title, body));
            return Task.CompletedTask;
        }
    }

    private sealed class StubFileStorage : IFileStorage
    {
        public List<string> Keys { get; } = [];

        public Task<string> UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct = default)
        {
            Keys.Add(objectKey);
            return Task.FromResult(objectKey);
        }

        public Task<string> GetUrlAsync(string objectKey, TimeSpan? expiry = null, CancellationToken ct = default) =>
            Task.FromResult($"https://storage.local/{objectKey}");

        public Task DeleteAsync(string objectKey, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private static SmartFitnessDbContext CreateDb(string name) =>
        new(new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"{name}_{Guid.NewGuid():N}")
            .Options);

    [Fact]
    public async Task WaterTracking_AddUndo_AndServerPushReminder_WorkEndToEnd()
    {
        await using var db = CreateDb("pwa_water");
        var nowUtc = VietnamTime.NowUtc;
        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = "pwa.water@seed.local",
            FullName = "HV Nước",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Users.Add(member);
        db.PushSubscriptionRecords.Add(new PushSubscriptionRecord
        {
            Id = Guid.NewGuid(),
            UserId = member.Id,
            Endpoint = "https://push.example.local/sub/1",
            P256dh = "p256dh-key",
            Auth = "auth-key",
            CreatedAt = nowUtc
        });
        await db.SaveChangesAsync();

        var eventLogs = new EventLogService(db);
        var pushClient = new CapturingWebPushClient();
        var notifService = new NotificationService(
            db,
            new NullNotificationRealtimeNotifier(),
            pushClient,
            eventLogs,
            NullLogger<NotificationService>.Instance);
        var storage = new StubFileStorage();
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var service = new MemberPwaService(db, notifService, storage, eventLogs, config);

        var s1 = await service.AddWaterAsync(member.Id, new AddWaterIntakeRequest(250));
        Assert.Equal(250, s1.ConsumedMl);

        var s2 = await service.AddWaterAsync(member.Id, new AddWaterIntakeRequest(500));
        Assert.Equal(750, s2.ConsumedMl);
        Assert.Equal(2, s2.Entries.Count);

        var s3 = await service.UndoLastWaterAsync(member.Id);
        Assert.Equal(250, s3.ConsumedMl);
        Assert.Single(s3.Entries);

        var reminder = await service.UpdateWaterReminderAsync(
            member.Id,
            new UpdateWaterReminderRequest(true, 60, 0, 23));
        Assert.True(reminder.Enabled);
        Assert.Equal(1, reminder.ActivePushSubscriptionCount);

        var dispatched = await service.DispatchWaterReminderNowAsync(member.Id);
        Assert.Equal(nameof(NotificationType.WaterReminder), dispatched.Type);
        Assert.Single(pushClient.Sent);

        // Cron job respects interval cooldown (recently sent -> 0)
        var jobs = new MaintenanceBackgroundJobs(db, notifService, eventLogs);
        var cronCount = await jobs.SendWaterRemindersAsync();
        Assert.Equal(0, cronCount);
    }

    [Fact]
    public async Task MealPhoto_And_StravaWebOAuth_WorkWithValidation()
    {
        await using var db = CreateDb("pwa_meal_strava");
        var nowUtc = VietnamTime.NowUtc;
        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = "pwa.strava@seed.local",
            FullName = "HV Strava",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Users.Add(member);
        await db.SaveChangesAsync();

        var eventLogs = new EventLogService(db);
        var notifService = new NotificationService(
            db,
            new NullNotificationRealtimeNotifier(),
            new CapturingWebPushClient(),
            eventLogs,
            NullLogger<NotificationService>.Instance);
        var storage = new StubFileStorage();
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var service = new MemberPwaService(db, notifService, storage, eventLogs, config);

        // Valid JPEG magic bytes (0xFF 0xD8 0xFF)
        await using (var jpegStream = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10]))
        {
            var uploaded = await service.UploadMealPhotoAsync(
                member.Id,
                "lunch.jpg",
                jpegStream.Length,
                jpegStream,
                "Lunch");
            Assert.Contains("meal-photos/", uploaded.ObjectKey);
            Assert.Equal("image/jpeg", uploaded.ContentType);
        }

        // Spoofed image rejected with 400
        await using (var spoofed = new MemoryStream(Encoding.UTF8.GetBytes("not-an-image")))
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() =>
                service.UploadMealPhotoAsync(member.Id, "fake.jpg", spoofed.Length, spoofed));
            Assert.Equal(400, ex.StatusCode);
        }

        // Strava Web OAuth sandbox authorize -> exchange -> disconnect
        var authUrl = service.BuildStravaAuthorizeUrl(member.Id, "http://localhost:5173/member/tools");
        Assert.True(authUrl.IsSandboxFallback);
        Assert.Contains("strava_code=", authUrl.AuthorizeUrl);

        var connected = await service.ExchangeStravaCodeAsync(
            member.Id,
            new StravaExchangeRequest("strava_sandbox_code_123", authUrl.State));
        Assert.True(connected.Connected);
        Assert.Equal("sandbox-oauth", connected.Mode);

        var disconnected = await service.DisconnectStravaAsync(member.Id);
        Assert.False(disconnected.Connected);
    }
}
