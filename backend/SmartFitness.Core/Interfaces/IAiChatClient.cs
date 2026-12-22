using SmartFitness.Core.DTOs.Ai;

namespace SmartFitness.Core.Interfaces;

public interface IAiChatClient
{
    Task<AiChatClientResult> AskAsync(
        AiChatProxyRequest request,
        CancellationToken ct = default);
}
