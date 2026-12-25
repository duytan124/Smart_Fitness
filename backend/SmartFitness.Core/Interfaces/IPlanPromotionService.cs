using SmartFitness.Core.DTOs.Billing;

namespace SmartFitness.Core.Interfaces;

public interface IPlanPromotionService
{
    Task<IReadOnlyList<MembershipPlanDto>> ListMembershipPlansAsync(
        bool includeDiscontinued,
        CancellationToken ct = default);

    Task<MembershipPlanDto> CreateMembershipPlanAsync(
        CreateMembershipPlanRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MembershipPlanDto> UpdateMembershipPlanAsync(
        Guid id,
        UpdateMembershipPlanRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MembershipPlanDto> DiscontinueMembershipPlanAsync(
        Guid id,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<IReadOnlyList<PtPackageDto>> ListPtPackagesAsync(
        bool includeDiscontinued,
        CancellationToken ct = default);

    Task<PtPackageDto> CreatePtPackageAsync(
        CreatePtPackageRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<PtPackageDto> UpdatePtPackageAsync(
        Guid id,
        UpdatePtPackageRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<PtPackageDto> DiscontinuePtPackageAsync(
        Guid id,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<IReadOnlyList<PromotionDto>> ListPromotionsAsync(CancellationToken ct = default);

    Task<IReadOnlyList<PromotionDto>> ListActivePromotionsAsync(CancellationToken ct = default);

    Task<IReadOnlyList<PromotionDto>> ListActivePromotionsAsync(
        Guid? memberId,
        CancellationToken ct = default);

    Task<IReadOnlyList<MemberVoucherDto>> ListMemberVouchersAsync(
        Guid memberId,
        CancellationToken ct = default);

    Task<int> DistributeActiveVouchersToMemberAsync(
        Guid memberId,
        CancellationToken ct = default);

    Task<PromotionDto> CreatePromotionAsync(
        CreatePromotionRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<PromotionDto> UpdatePromotionAsync(
        Guid id,
        UpdatePromotionRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<PromotionPreviewDto> PreviewPromotionAsync(
        PreviewPromotionRequest request,
        CancellationToken ct = default);
}
