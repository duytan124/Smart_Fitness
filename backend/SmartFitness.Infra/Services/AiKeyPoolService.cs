using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class AiKeyPoolService(
    SmartFitnessDbContext dbContext,
    AiKeyPoolOptions options,
    IEventLogService eventLogService,
    ILogger<AiKeyPoolService> logger) : IAiKeyPoolService
{
    private readonly byte[] _encryptionKeyBytes = AesGcmSecretProtector.DeriveKey(options.EncryptionKey);

    public async Task<AiApiKeyDto> AddKeyAsync(
        string provider,
        string label,
        string rawApiKey,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var normalizedProvider = NormalizeProvider(provider);
        var trimmedLabel = (label ?? string.Empty).Trim();
        var trimmedKey = (rawApiKey ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(normalizedProvider) || normalizedProvider.Length > 32)
        {
            throw new DomainException(
                "INVALID_AI_KEY_PROVIDER",
                "Nhà cung cấp khóa AI không hợp lệ (tối đa 32 ký tự).",
                400);
        }

        if (string.IsNullOrWhiteSpace(trimmedLabel) || trimmedLabel.Length > 100)
        {
            throw new DomainException(
                "INVALID_AI_KEY_LABEL",
                "Nhãn khóa API không được để trống và tối đa 100 ký tự.",
                400);
        }

        if (string.IsNullOrWhiteSpace(trimmedKey) || trimmedKey.Length < 8)
        {
            throw new DomainException(
                "INVALID_AI_KEY_VALUE",
                "Khóa API không hợp lệ (tối thiểu 8 ký tự).",
                400);
        }

        var (ciphertext, iv) = AesGcmSecretProtector.Encrypt(trimmedKey, _encryptionKeyBytes);
        var keyHint = AesGcmSecretProtector.BuildKeyHint(trimmedKey);
        var nowUtc = VietnamTime.NowUtc;

        var entity = new AiApiKey
        {
            Id = Guid.NewGuid(),
            Provider = normalizedProvider,
            Label = trimmedLabel,
            KeyCiphertext = ciphertext,
            KeyIv = iv,
            KeyHint = keyHint,
            Status = AiKeyStatus.Active,
            CooldownUntil = null,
            LastUsedAt = null,
            FailureCount = 0,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.AiApiKeys.Add(entity);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: UserRole.Admin.ToString(),
            action: "ai_key.added",
            entity: "ai_api_keys",
            entityId: entity.Id.ToString(),
            metadata: new
            {
                entity.Provider,
                entity.Label,
                entity.KeyHint,
                status = entity.Status.ToString()
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapDto(entity);
    }

    public async Task<IReadOnlyList<AiApiKeyDto>> ListKeysAsync(CancellationToken ct = default)
    {
        var items = await dbContext.AiApiKeys
            .AsNoTracking()
            .ToListAsync(ct);

        return items
            .OrderByDescending(x => x.CreatedAt)
            .Select(MapDto)
            .ToList();
    }

    public async Task DeleteKeyAsync(
        Guid keyId,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var entity = await dbContext.AiApiKeys
            .FirstOrDefaultAsync(x => x.Id == keyId, ct)
            ?? throw new DomainException(
                "AI_KEY_NOT_FOUND",
                "Không tìm thấy khóa API cần xóa.",
                404);

        var provider = entity.Provider;
        var label = entity.Label;
        var keyHint = entity.KeyHint;

        dbContext.AiApiKeys.Remove(entity);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: UserRole.Admin.ToString(),
            action: "ai_key.deleted",
            entity: "ai_api_keys",
            entityId: keyId.ToString(),
            metadata: new
            {
                provider,
                label,
                keyHint
            },
            ipAddress: ipAddress,
            ct: ct);
    }

    public async Task<AcquiredAiKey?> AcquireNextKeyAsync(
        string provider,
        DateTimeOffset nowUtc,
        CancellationToken ct = default)
    {
        var normalizedProvider = NormalizeProvider(provider);
        var keys = await dbContext.AiApiKeys
            .Where(x => x.Provider == normalizedProvider && x.Status != AiKeyStatus.Disabled)
            .ToListAsync(ct);

        if (keys.Count == 0)
        {
            return null;
        }

        var changed = false;
        foreach (var key in keys)
        {
            if (key.Status == AiKeyStatus.CoolingDown
                && (!key.CooldownUntil.HasValue || key.CooldownUntil.Value <= nowUtc))
            {
                key.Status = AiKeyStatus.Active;
                key.CooldownUntil = null;
                key.UpdatedAt = nowUtc;
                changed = true;
            }
        }

        var candidates = keys
            .Where(x => x.Status == AiKeyStatus.Active)
            .OrderBy(x => x.LastUsedAt ?? DateTimeOffset.MinValue)
            .ThenBy(x => x.CreatedAt)
            .ToList();

        foreach (var candidate in candidates)
        {
            try
            {
                var decrypted = AesGcmSecretProtector.Decrypt(
                    candidate.KeyCiphertext,
                    candidate.KeyIv,
                    _encryptionKeyBytes);

                candidate.LastUsedAt = nowUtc;
                candidate.UpdatedAt = nowUtc;
                await dbContext.SaveChangesAsync(ct);

                return new AcquiredAiKey(candidate.Id, candidate.Provider, decrypted);
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
            {
                logger.LogWarning(
                    ex,
                    "Không thể giải mã khóa API {KeyId} ({KeyHint}) — tự động tạm ngưng khóa lỗi.",
                    candidate.Id,
                    candidate.KeyHint);

                candidate.Status = AiKeyStatus.Disabled;
                candidate.UpdatedAt = nowUtc;
                changed = true;
            }
        }

        if (changed)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        return null;
    }

    public async Task ReportSuccessAsync(Guid keyId, CancellationToken ct = default)
    {
        var entity = await dbContext.AiApiKeys
            .FirstOrDefaultAsync(x => x.Id == keyId, ct);

        if (entity is null)
        {
            return;
        }

        entity.FailureCount = 0;
        if (entity.Status == AiKeyStatus.CoolingDown)
        {
            entity.Status = AiKeyStatus.Active;
        }

        entity.CooldownUntil = null;
        entity.UpdatedAt = VietnamTime.NowUtc;
        await dbContext.SaveChangesAsync(ct);
    }

    public async Task ReportFailureAsync(
        Guid keyId,
        bool isRateLimitOrUnavailable,
        CancellationToken ct = default)
    {
        var entity = await dbContext.AiApiKeys
            .FirstOrDefaultAsync(x => x.Id == keyId, ct);

        if (entity is null)
        {
            return;
        }

        var nowUtc = VietnamTime.NowUtc;
        entity.FailureCount += 1;
        entity.UpdatedAt = nowUtc;

        if (isRateLimitOrUnavailable && entity.Status != AiKeyStatus.Disabled)
        {
            var cooldownSeconds = options.CooldownSeconds > 0
                ? options.CooldownSeconds
                : AiComplianceConstants.DefaultCooldownSeconds;
            entity.Status = AiKeyStatus.CoolingDown;
            entity.CooldownUntil = nowUtc.AddSeconds(cooldownSeconds);
        }

        await dbContext.SaveChangesAsync(ct);
    }

    private static string NormalizeProvider(string? provider) =>
        string.IsNullOrWhiteSpace(provider)
            ? AiComplianceConstants.DefaultGeminiProvider
            : provider.Trim().ToLowerInvariant();

    private static AiApiKeyDto MapDto(AiApiKey entity) =>
        new(
            Id: entity.Id,
            Provider: entity.Provider,
            Label: entity.Label,
            KeyHint: entity.KeyHint,
            Status: entity.Status.ToString(),
            StatusLabel: entity.Status.ToVietnameseLabel(),
            CooldownUntil: entity.CooldownUntil,
            LastUsedAt: entity.LastUsedAt,
            FailureCount: entity.FailureCount,
            CreatedAt: entity.CreatedAt,
            UpdatedAt: entity.UpdatedAt);
}
