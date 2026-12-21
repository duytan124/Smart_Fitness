using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class EventLogService(SmartFitnessDbContext dbContext) : IEventLogService
{
    public async Task LogAsync(
        Guid? actorId,
        string? actorRole,
        string action,
        string entity,
        string? entityId,
        object? metadata,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var sanitizedMetadata = LogSanitizer.SanitizeObject(metadata);

        var entry = new EventLog
        {
            Id = Guid.NewGuid(),
            ActorId = actorId,
            ActorRole = actorRole,
            Action = action,
            Entity = entity,
            EntityId = entityId,
            MetadataJson = sanitizedMetadata,
            IpAddress = ipAddress,
            CreatedAt = VietnamTime.NowUtc
        };

        dbContext.EventLogs.Add(entry);
        await dbContext.SaveChangesAsync(ct);
    }
}
