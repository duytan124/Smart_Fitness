using SmartFitness.Core.DTOs.Ai;

namespace SmartFitness.Core.Interfaces;

public interface IAiRoadmapClient
{
    Task<AiRoadmapClientResult> GenerateRoadmapAsync(
        AiRoadmapProxyRequest request,
        CancellationToken ct = default);
}
