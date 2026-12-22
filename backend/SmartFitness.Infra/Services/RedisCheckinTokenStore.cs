using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using StackExchange.Redis;

namespace SmartFitness.Infra.Services;

/// <summary>
/// Lưu trữ token QR động dùng một lần (BR-13).
/// Ưu tiên Redis GETDEL nguyên tử; tự động dự phòng sang bộ nhớ an toàn luồng khi Redis ngắt kết nối (dev/test offline).
/// </summary>
public sealed class RedisCheckinTokenStore(
    ILogger<RedisCheckinTokenStore> logger,
    IConnectionMultiplexer? redis = null) : ICheckinTokenStore
{
    private const string JtiKeyPrefix = "qr:checkin:";
    private const string ShortKeyPrefix = "qr:short:";

    private readonly object _sync = new();
    private readonly ConcurrentDictionary<string, MemoryTokenEntry> _byJti = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _shortToJti = new(StringComparer.Ordinal);

    private sealed record MemoryTokenEntry(Guid MemberId, string? ShortCode, DateTimeOffset ExpiresAt);

    public async Task StoreAsync(
        string jti,
        string? shortCode,
        Guid memberId,
        TimeSpan ttl,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jti);
        ct.ThrowIfCancellationRequested();

        if (memberId == Guid.Empty)
        {
            throw new ArgumentException("MemberId không được rỗng.", nameof(memberId));
        }

        if (ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), "TTL phải lớn hơn 0.");
        }

        var normalizedJti = jti.Trim();
        var normalizedShort = DynamicQrSigner.NormalizeShortCode(shortCode);
        var hasShort = !string.IsNullOrEmpty(normalizedShort);

        if (redis is { IsConnected: true })
        {
            try
            {
                var db = redis.GetDatabase();
                var payload = hasShort ? $"{memberId:N}|{normalizedShort}" : memberId.ToString("N");
                var storedJti = await db.StringSetAsync(BuildJtiKey(normalizedJti), payload, ttl);
                if (!storedJti)
                {
                    throw new InvalidOperationException("Không thể lưu token QR check-in vào Redis.");
                }

                if (hasShort)
                {
                    await db.StringSetAsync(BuildShortKey(normalizedShort), normalizedJti, ttl);
                }

                return;
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                logger.LogWarning(
                    ex,
                    "Redis không khả dụng khi lưu token QR check-in (jti={Jti}); chuyển sang lưu trữ bộ nhớ nội bộ.",
                    normalizedJti);
            }
        }

        var expiresAt = VietnamTime.NowUtc.Add(ttl);
        lock (_sync)
        {
            PruneExpiredLocked(VietnamTime.NowUtc);
            _byJti[normalizedJti] = new MemoryTokenEntry(memberId, hasShort ? normalizedShort : null, expiresAt);
            if (hasShort)
            {
                _shortToJti[normalizedShort] = normalizedJti;
            }
        }
    }

    public async Task<Guid?> ConsumeByJtiAsync(string jti, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(jti))
        {
            return null;
        }

        ct.ThrowIfCancellationRequested();
        var normalizedJti = jti.Trim();

        if (redis is { IsConnected: true })
        {
            try
            {
                var db = redis.GetDatabase();
                var raw = await db.StringGetDeleteAsync(BuildJtiKey(normalizedJti));
                if (!raw.IsNullOrEmpty && TryParseRedisPayload(raw.ToString(), out var memberId, out var linkedShortCode))
                {
                    if (!string.IsNullOrEmpty(linkedShortCode))
                    {
                        await db.KeyDeleteAsync(BuildShortKey(linkedShortCode));
                    }

                    return memberId;
                }

                return null;
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                logger.LogWarning(
                    ex,
                    "Redis không khả dụng khi tiêu thụ token QR check-in (jti={Jti}).",
                    normalizedJti);
                return null;
            }
        }

        var nowUtc = VietnamTime.NowUtc;
        lock (_sync)
        {
            PruneExpiredLocked(nowUtc);
            if (!_byJti.TryRemove(normalizedJti, out var entry))
            {
                return null;
            }

            if (!string.IsNullOrEmpty(entry.ShortCode) &&
                _shortToJti.TryGetValue(entry.ShortCode, out var mappedJti) &&
                string.Equals(mappedJti, normalizedJti, StringComparison.Ordinal))
            {
                _shortToJti.TryRemove(entry.ShortCode, out _);
            }

            return entry.ExpiresAt > nowUtc ? entry.MemberId : null;
        }
    }

    public async Task<Guid?> ConsumeByShortCodeAsync(string shortCode, CancellationToken ct = default)
    {
        var normalizedShort = DynamicQrSigner.NormalizeShortCode(shortCode);
        if (string.IsNullOrEmpty(normalizedShort))
        {
            return null;
        }

        ct.ThrowIfCancellationRequested();

        if (redis is { IsConnected: true })
        {
            try
            {
                var db = redis.GetDatabase();
                // Xóa nguyên tử cả ánh xạ short code lẫn token QR gốc để chống dùng lại từ cả hai kênh.
                var jtiValue = await db.StringGetDeleteAsync(BuildShortKey(normalizedShort));
                if (jtiValue.IsNullOrEmpty)
                {
                    return null;
                }

                var raw = await db.StringGetDeleteAsync(BuildJtiKey(jtiValue.ToString()));
                if (raw.IsNullOrEmpty || !TryParseRedisPayload(raw.ToString(), out var memberId, out _))
                {
                    return null;
                }

                return memberId;
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException)
            {
                logger.LogWarning(
                    ex,
                    "Redis không khả dụng khi tiêu thụ mã ngắn check-in.");
                return null;
            }
        }

        var nowUtc = VietnamTime.NowUtc;
        lock (_sync)
        {
            PruneExpiredLocked(nowUtc);
            if (!_shortToJti.TryRemove(normalizedShort, out var jti))
            {
                return null;
            }

            if (!_byJti.TryRemove(jti, out var entry))
            {
                return null;
            }

            return entry.ExpiresAt > nowUtc ? entry.MemberId : null;
        }
    }

    private void PruneExpiredLocked(DateTimeOffset nowUtc)
    {
        foreach (var (jti, entry) in _byJti)
        {
            if (entry.ExpiresAt <= nowUtc && _byJti.TryRemove(jti, out var removed))
            {
                if (!string.IsNullOrEmpty(removed.ShortCode) &&
                    _shortToJti.TryGetValue(removed.ShortCode, out var mappedJti) &&
                    string.Equals(mappedJti, jti, StringComparison.Ordinal))
                {
                    _shortToJti.TryRemove(removed.ShortCode, out _);
                }
            }
        }
    }

    private static string BuildJtiKey(string jti) => $"{JtiKeyPrefix}{jti}";

    private static string BuildShortKey(string shortCode) => $"{ShortKeyPrefix}{shortCode}";

    private static bool TryParseRedisPayload(string raw, out Guid memberId, out string? shortCode)
    {
        memberId = Guid.Empty;
        shortCode = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var sepIndex = raw.IndexOf('|');
        var memberPart = sepIndex >= 0 ? raw[..sepIndex] : raw;
        if (!Guid.TryParseExact(memberPart, "N", out memberId) || memberId == Guid.Empty)
        {
            return false;
        }

        if (sepIndex >= 0 && sepIndex + 1 < raw.Length)
        {
            shortCode = raw[(sepIndex + 1)..];
        }

        return true;
    }
}
