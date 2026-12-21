namespace SmartFitness.Core.Interfaces;

public interface IEventLogService
{
    Task LogAsync(
        Guid? actorId,
        string? actorRole,
        string action,
        string entity,
        string? entityId,
        object? metadata,
        string? ipAddress,
        CancellationToken ct = default);
}
