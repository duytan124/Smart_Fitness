using SmartFitness.Core.DTOs.Workout;

namespace SmartFitness.Core.Interfaces;

public interface IAiExtractClient
{
    Task<IReadOnlyList<AiExtractedWorkoutItemDto>> ExtractAsync(
        string fileName,
        byte[] fileBytes,
        IReadOnlyList<AiExtractCatalogItem> catalog,
        CancellationToken ct = default);
}
