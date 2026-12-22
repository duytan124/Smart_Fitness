using SmartFitness.Core.DTOs.Admin;

namespace SmartFitness.Core.Interfaces;

public interface IAdminDashboardService
{
    Task<AdminDashboardKpiDto> GetKpiAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default);

    Task<ReportExportResult> ExportReportAsync(
        DateOnly from,
        DateOnly to,
        string format,
        Guid adminId,
        string? ipAddress,
        CancellationToken ct = default);
}
