using SmartFitness.Core.DTOs.Profiles;

namespace SmartFitness.Core.Interfaces;

public interface IMemberProfileService
{
    Task<MemberProfileDto> GetProfileAsync(Guid memberId, CancellationToken ct = default);

    Task<MemberProfileDto> UpdateProfileAsync(
        Guid memberId,
        UpdateMemberProfileRequest request,
        Guid actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default);

    Task<IReadOnlyList<BodyMeasurementDto>> ListBodyMeasurementsAsync(
        Guid memberId,
        CancellationToken ct = default);

    Task<BodyMeasurementDto> AddBodyMeasurementAsync(
        Guid memberId,
        AddBodyMeasurementRequest request,
        Guid actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default);

    Task<IReadOnlyList<MemberInjuryDto>> ListInjuriesAsync(
        Guid memberId,
        CancellationToken ct = default);

    Task<MemberInjuryDto> AddInjuryAsync(
        Guid memberId,
        AddInjuryRequest request,
        Guid actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MemberInjuryDto> UpdateInjuryAsync(
        Guid memberId,
        Guid injuryId,
        UpdateInjuryRequest request,
        Guid actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default);
}
