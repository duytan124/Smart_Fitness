namespace SmartFitness.Core.Interfaces;

public interface IUserLockCache
{
    Task<bool> IsUserLockedAsync(Guid userId, CancellationToken ct = default);
    Task SetUserLockedAsync(Guid userId, bool isLocked, CancellationToken ct = default);
}
