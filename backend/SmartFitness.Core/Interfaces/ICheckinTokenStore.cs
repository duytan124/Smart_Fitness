namespace SmartFitness.Core.Interfaces;

public interface ICheckinTokenStore
{
    Task StoreAsync(string jti, string? shortCode, Guid memberId, TimeSpan ttl, CancellationToken ct = default);

    Task<Guid?> ConsumeByJtiAsync(string jti, CancellationToken ct = default);

    Task<Guid?> ConsumeByShortCodeAsync(string shortCode, CancellationToken ct = default);
}
