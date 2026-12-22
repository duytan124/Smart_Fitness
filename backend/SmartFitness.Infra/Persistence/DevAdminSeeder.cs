using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;

namespace SmartFitness.Infra.Persistence;

public static class DevAdminSeeder
{
    public const string SeedAdminEmail = "admin@seed.local";
    private const string SeedAdminPassword = "Admin@123456";
    private const string SeedAdminFullName = "Quản trị viên Smart Fitness";

    public static async Task SeedAsync(
        IServiceProvider serviceProvider,
        ILogger logger,
        CancellationToken ct = default)
    {
        using var scope = serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SmartFitnessDbContext>();

        var exists = await dbContext.Users
            .AnyAsync(u => u.Email == SeedAdminEmail, ct);

        if (exists)
        {
            return;
        }

        var nowUtc = VietnamTime.NowUtc;
        var adminUser = new User
        {
            Id = Guid.NewGuid(),
            Email = SeedAdminEmail,
            Phone = null,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(SeedAdminPassword, workFactor: 11),
            FullName = SeedAdminFullName,
            Role = UserRole.Admin,
            IsLocked = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.Users.Add(adminUser);
        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation("Đã khởi tạo tài khoản quản trị viên mẫu ({Email}).", SeedAdminEmail);
    }
}
