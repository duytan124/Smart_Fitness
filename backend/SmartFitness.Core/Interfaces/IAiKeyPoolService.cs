using SmartFitness.Core.DTOs.Ai;

namespace SmartFitness.Core.Interfaces;

public interface IAiKeyPoolService
{
    Task<AiApiKeyDto> AddKeyAsync(
        string provider,
        string label,
        string rawApiKey,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<AiApiKeyDto>> ListKeysAsync(CancellationToken ct = default);

    Task DeleteKeyAsync(
        Guid keyId,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<AcquiredAiKey?> AcquireNextKeyAsync(
        string provider,
        DateTimeOffset nowUtc,
        CancellationToken ct = default);

    Task ReportSuccessAsync(Guid keyId, CancellationToken ct = default);

    Task ReportFailureAsync(
        Guid keyId,
        bool isRateLimitOrUnavailable,
        CancellationToken ct = default);
}
