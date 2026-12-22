using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;

namespace SmartFitness.Infra.Persistence;

public sealed record PerfSeedResult(
    int MembersAdded,
    int InvoicesAdded,
    int CheckinsAdded,
    int TotalPerfMembers,
    int TotalCheckins);

/// <summary>
/// Bộ sinh dữ liệu kiểm thử hiệu năng (NFR): mặc định 5.000 hội viên giả + 15.000 lượt check-in (500/ngày × 30 ngày) + hóa đơn đã thanh toán.
/// Hoàn toàn không có PII thật (perfXXXX@seed.local), dùng 1 BCrypt hash tính sẵn và tắt AutoDetectChanges theo lô để chạy nhanh trong vài giây.
/// </summary>
public static class PerfBenchmarkSeeder
{
    public const string PerfPlanName = "Gói Hiệu năng Mẫu (1 tháng)";
    private const int BatchSize = 1000;

    // Tính 1 lần duy nhất trong tiến trình thay vì băm BCrypt 5.000 lần.
    private static readonly Lazy<string> SharedPasswordHash =
        new(() => BCrypt.Net.BCrypt.HashPassword("Perf@123456", workFactor: 11));

    public static async Task<PerfSeedResult> SeedAsync(
        IServiceProvider serviceProvider,
        ILogger? logger = null,
        int memberCount = 5000,
        int days = 30,
        int checkinsPerDay = 500,
        CancellationToken ct = default)
    {
        using var scope = serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SmartFitnessDbContext>();
        var result = await SeedAsync(dbContext, memberCount, days, checkinsPerDay, ct);

        logger?.LogInformation(
            "Đã đồng bộ dữ liệu perf: +{Members} hội viên, +{Invoices} hóa đơn, +{Checkins} check-in (tổng perf={TotalMembers}, check-in={TotalCheckins}).",
            result.MembersAdded,
            result.InvoicesAdded,
            result.CheckinsAdded,
            result.TotalPerfMembers,
            result.TotalCheckins);

        return result;
    }

    public static async Task<PerfSeedResult> SeedAsync(
        SmartFitnessDbContext dbContext,
        int memberCount = 5000,
        int days = 30,
        int checkinsPerDay = 500,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(memberCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(days);
        ArgumentOutOfRangeException.ThrowIfNegative(checkinsPerDay);

        var nowUtc = VietnamTime.NowUtc;
        var todayVn = VietnamTime.Today;
        var passwordHash = SharedPasswordHash.Value;

        var perfPlan = await dbContext.MembershipPlans
            .FirstOrDefaultAsync(p => p.Name == PerfPlanName, ct);
        if (perfPlan is null)
        {
            perfPlan = new MembershipPlan
            {
                Id = Guid.NewGuid(),
                Name = PerfPlanName,
                Description = "Gói dữ liệu tổng hợp phục vụ kiểm thử hiệu năng (NFR).",
                DurationDays = 30,
                DurationMonths = 1,
                PriceVnd = 500_000m,
                IsDiscontinued = false,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            dbContext.MembershipPlans.Add(perfPlan);
            await dbContext.SaveChangesAsync(ct);
        }

        var existingPerfUsers = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Email != null && u.Email.StartsWith("perf") && u.Email.EndsWith("@seed.local"))
            .Select(u => new { u.Id, u.Email })
            .ToListAsync(ct);

        var existingByEmail = existingPerfUsers.ToDictionary(u => u.Email!, u => u.Id, StringComparer.OrdinalIgnoreCase);
        var memberIds = new List<Guid>(memberCount);

        var previousAutoDetect = dbContext.ChangeTracker.AutoDetectChangesEnabled;
        var membersAdded = 0;
        var invoicesAdded = 0;
        var checkinsAdded = 0;

        try
        {
            dbContext.ChangeTracker.AutoDetectChangesEnabled = false;

            var userBatch = new List<User>(BatchSize);
            var profileBatch = new List<MemberProfile>(BatchSize);
            var invoiceBatch = new List<Invoice>(BatchSize);
            var subBatch = new List<Subscription>(BatchSize);

            for (var i = 1; i <= memberCount; i++)
            {
                var email = $"perf{i:D4}@seed.local";
                if (existingByEmail.TryGetValue(email, out var existingId))
                {
                    memberIds.Add(existingId);
                    continue;
                }

                var userId = Guid.NewGuid();
                memberIds.Add(userId);

                var createdDayOffset = i % Math.Max(1, days);
                var paidAt = nowUtc.AddDays(-createdDayOffset);
                var isExpired = i % 20 == 0;
                var isFrozen = !isExpired && i % 25 == 0;
                var status = isExpired
                    ? SubscriptionRecordStatus.Expired
                    : isFrozen
                        ? SubscriptionRecordStatus.Frozen
                        : SubscriptionRecordStatus.Active;

                userBatch.Add(new User
                {
                    Id = userId,
                    Email = email,
                    Phone = null,
                    PasswordHash = passwordHash,
                    FullName = $"Hội viên Perf {i:D4}",
                    Role = UserRole.Member,
                    IsLocked = false,
                    CreatedAt = paidAt,
                    UpdatedAt = paidAt
                });

                profileBatch.Add(new MemberProfile
                {
                    UserId = userId,
                    DateOfBirth = new DateOnly(1990 + (i % 15), 1 + (i % 12), 1 + (i % 28)),
                    Gender = i % 2 == 0 ? Gender.Female : Gender.Male,
                    HeightCm = 160m + (i % 20),
                    WeightKg = 52m + (i % 28),
                    ActivityLevel = ActivityLevel.Moderate,
                    Goal = FitnessGoal.Maintain,
                    HasActiveInjuryAlert = false,
                    UpdatedAt = paidAt
                });

                var invoiceId = Guid.NewGuid();
                invoiceBatch.Add(new Invoice
                {
                    Id = invoiceId,
                    MemberId = userId,
                    PlanKind = SubscriptionKind.Hv,
                    MembershipPlanId = perfPlan.Id,
                    OriginalAmountVnd = perfPlan.PriceVnd,
                    DiscountAmountVnd = 0m,
                    FinalAmountVnd = perfPlan.PriceVnd,
                    PaymentMethod = i % 2 == 0 ? PaymentMethod.Cash : PaymentMethod.VnPay,
                    Status = InvoiceStatus.Paid,
                    VnpTxnRef = $"PERF-INV-{i:D6}",
                    VnpResponseCode = i % 2 == 0 ? null : "00",
                    PaidAt = paidAt,
                    ExpiresAt = paidAt.AddMinutes(30),
                    CreatedAt = paidAt,
                    UpdatedAt = paidAt
                });

                subBatch.Add(new Subscription
                {
                    Id = Guid.NewGuid(),
                    MemberId = userId,
                    Kind = SubscriptionKind.Hv,
                    MembershipPlanId = perfPlan.Id,
                    InvoiceId = invoiceId,
                    Status = status,
                    StartAt = isExpired ? paidAt.AddDays(-60) : paidAt,
                    EndAt = isExpired ? nowUtc.AddDays(-5) : nowUtc.AddDays(25),
                    FreezeUsed = isFrozen,
                    FrozenAt = isFrozen ? nowUtc.AddDays(-2) : null,
                    DurationMonthsSnapshot = isFrozen ? 3 : 1,
                    CreatedAt = paidAt,
                    UpdatedAt = paidAt
                });

                membersAdded++;
                invoicesAdded++;

                if (userBatch.Count >= BatchSize)
                {
                    dbContext.Users.AddRange(userBatch);
                    dbContext.MemberProfiles.AddRange(profileBatch);
                    dbContext.Invoices.AddRange(invoiceBatch);
                    dbContext.Subscriptions.AddRange(subBatch);
                    await dbContext.SaveChangesAsync(ct);

                    userBatch.Clear();
                    profileBatch.Clear();
                    invoiceBatch.Clear();
                    subBatch.Clear();
                }
            }

            if (userBatch.Count > 0)
            {
                dbContext.Users.AddRange(userBatch);
                dbContext.MemberProfiles.AddRange(profileBatch);
                dbContext.Invoices.AddRange(invoiceBatch);
                dbContext.Subscriptions.AddRange(subBatch);
                await dbContext.SaveChangesAsync(ct);
            }

            var targetCheckins = days * checkinsPerDay;
            var existingCheckinCount = await dbContext.CheckinLogs.CountAsync(ct);
            if (existingCheckinCount < targetCheckins && memberIds.Count > 0)
            {
                var checkinBatch = new List<CheckinLog>(BatchSize);
                var startDay = todayVn.AddDays(-(days - 1));
                var remaining = targetCheckins - existingCheckinCount;
                var totalEmitted = 0;

                for (var d = 0; d < days && totalEmitted < remaining; d++)
                {
                    var vnDate = startDay.AddDays(d);
                    for (var c = 0; c < checkinsPerDay && totalEmitted < remaining; c++)
                    {
                        var memberId = memberIds[(d * checkinsPerDay + c) % memberIds.Count];
                        var hourVn = 5 + ((c * 7 + d) % 17); // 05:00..21:00
                        var minuteVn = c % 60;
                        var checkedInAt = new DateTimeOffset(
                            vnDate.Year,
                            vnDate.Month,
                            vnDate.Day,
                            hourVn,
                            minuteVn,
                            0,
                            TimeSpan.FromHours(7)).ToUniversalTime();

                        checkinBatch.Add(new CheckinLog
                        {
                            Id = Guid.NewGuid(),
                            MemberId = memberId,
                            Method = CheckinMethod.Qr,
                            Status = CheckinStatus.Success,
                            IsFirstCheckinToday = true,
                            VietnamDate = vnDate,
                            CheckedInAt = checkedInAt
                        });

                        totalEmitted++;
                        checkinsAdded++;

                        if (checkinBatch.Count >= BatchSize)
                        {
                            dbContext.CheckinLogs.AddRange(checkinBatch);
                            await dbContext.SaveChangesAsync(ct);
                            checkinBatch.Clear();
                        }
                    }
                }

                if (checkinBatch.Count > 0)
                {
                    dbContext.CheckinLogs.AddRange(checkinBatch);
                    await dbContext.SaveChangesAsync(ct);
                }
            }
        }
        finally
        {
            dbContext.ChangeTracker.AutoDetectChangesEnabled = previousAutoDetect;
        }

        var totalPerfMembers = await dbContext.Users
            .CountAsync(u => u.Email != null && u.Email.StartsWith("perf") && u.Email.EndsWith("@seed.local"), ct);
        var totalCheckins = await dbContext.CheckinLogs.CountAsync(ct);

        return new PerfSeedResult(
            MembersAdded: membersAdded,
            InvoicesAdded: invoicesAdded,
            CheckinsAdded: checkinsAdded,
            TotalPerfMembers: totalPerfMembers,
            TotalCheckins: totalCheckins);
    }
}
