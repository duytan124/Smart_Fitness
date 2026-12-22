using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Checkin;

namespace SmartFitness.Core.Interfaces;

public interface ICheckinService
{
    Task<QrTokenResponse> GenerateMemberQrAsync(Guid memberId, CancellationToken ct = default);

    Task<CheckinVerifyResult> VerifyQrCheckinAsync(
        Guid staffId,
        string tokenOrCode,
        CancellationToken ct = default,
        string? ipAddress = null);

    Task<PagedResult<CheckinLogDto>> ListCheckinLogsAsync(
        DateOnly? date,
        Guid? memberId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);

    Task<PagedResult<CheckinLogDto>> ListMemberCheckinsAsync(
        Guid memberId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);
}
