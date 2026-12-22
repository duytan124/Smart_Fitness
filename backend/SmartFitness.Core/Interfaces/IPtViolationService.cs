using SmartFitness.Core.DTOs.Payroll;

namespace SmartFitness.Core.Interfaces;

public interface IPtViolationService
{
    Task<PtViolationDto> SubmitExplanationAsync(
        Guid ptId,
        Guid violationId,
        string explanation,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtViolationDto> WaiveViolationAsync(
        Guid adminId,
        Guid violationId,
        string waiveReason,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtViolationListResponse> ListViolationsAsync(
        Guid? ptId = null,
        string? yearMonth = null,
        CancellationToken ct = default);
}
