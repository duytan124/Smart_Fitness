using SmartFitness.Core.DTOs.Admin;

namespace SmartFitness.Core.Interfaces;

public interface IChurnService
{
    Task<ChurnRunResultDto> RunDailyRuleAssessmentAsync(
        DateOnly? date = null,
        CancellationToken ct = default);

    Task<ChurnRiskListResponseDto> ListRisksAsync(
        DateOnly? date = null,
        CancellationToken ct = default);

    Task<ChurnRiskDetailDto> GetRiskDetailAsync(
        Guid assessmentId,
        Guid adminId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<ApproveRetentionResponseDto> ApproveAndNotifyRetentionAsync(
        Guid assessmentId,
        Guid adminId,
        string? customMessage,
        CancellationToken ct = default);

    Task<ChurnMlGateStatusDto> GetMlGateStatusAsync(
        CancellationToken ct = default);
}
