using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;
using StackExchange.Redis;

namespace SmartFitness.Infra.Services;

public sealed class UserLockCache(
    SmartFitnessDbContext dbContext,
    IMemoryCache memoryCache,
    ILogger<UserLockCache> logger,
    IConnectionMultiplexer? redis = null) : IUserLockCache
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);

    private static string BuildKey(Guid userId) => $"user:locked:{userId}";

    public async Task<bool> IsUserLockedAsync(Guid userId, CancellationToken ct = default)
    {
        var key = BuildKey(userId);

        if (redis is { IsConnected: true })
        {
            try
            {
                var redisValue = await redis.GetDatabase().StringGetAsync(key);
                if (redisValue.HasValue)
                {
                    var lockedFromRedis = redisValue == "1" || string.Equals(redisValue, "true", StringComparison.OrdinalIgnoreCase);
                    memoryCache.Set(key, lockedFromRedis, CacheTtl);
                    return lockedFromRedis;
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Không thể đọc trạng thái khóa từ Redis cho user {UserId}, chuyển sang bộ nhớ đệm/CSDL.", userId);
            }
        }

        if (memoryCache.TryGetValue(key, out bool lockedFromMemory))
        {
            return lockedFromMemory;
        }

        var userState = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.IsLocked,
                u.Role,
                StaffInactive = dbContext.StaffProfiles.Any(sp => sp.UserId == u.Id && !sp.IsActive),
                PtInactive = dbContext.PtProfiles.Any(pp => pp.UserId == u.Id && !pp.IsActive)
            })
            .FirstOrDefaultAsync(ct);

        if (userState is null)
        {
            return false;
        }

        var effectivelyLocked = userState.IsLocked
            || (userState.Role == Core.Enums.UserRole.Staff && userState.StaffInactive)
            || (userState.Role == Core.Enums.UserRole.PT && userState.PtInactive);

        await SetUserLockedAsync(userId, effectivelyLocked, ct);
        return effectivelyLocked;
    }

    public async Task SetUserLockedAsync(Guid userId, bool isLocked, CancellationToken ct = default)
    {
        var key = BuildKey(userId);
        memoryCache.Set(key, isLocked, CacheTtl);

        if (redis is { IsConnected: true })
        {
            try
            {
                await redis.GetDatabase().StringSetAsync(key, isLocked ? "1" : "0", CacheTtl);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Không thể cập nhật trạng thái khóa lên Redis cho user {UserId}.", userId);
            }
        }
    }
}
