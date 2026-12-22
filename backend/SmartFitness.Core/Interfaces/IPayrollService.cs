using SmartFitness.Core.DTOs.Payroll;

namespace SmartFitness.Core.Interfaces;

public interface IPayrollService
{
    Task<IReadOnlyList<PayrollPeriodDto>> GenerateMonthlyPayrollAsync(
        string yearMonth,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PayrollPeriodDto> LockPayrollPeriodAsync(
        Guid periodId,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PayrollPeriodDto> AddCarryoverAdjustmentAsync(
        AddAdjustmentRequest request,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<PayrollPeriodDto>> ListPayrollPeriodsAsync(
        string? yearMonth = null,
        Guid? ptId = null,
        CancellationToken ct = default);
}
