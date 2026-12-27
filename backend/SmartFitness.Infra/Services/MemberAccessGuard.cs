using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class MemberAccessGuard(SmartFitnessDbContext dbContext) : IMemberAccessGuard
{
    public Task<bool> IsPtAssignedToMemberAsync(
        Guid ptId,
        Guid memberId,
        CancellationToken ct = default) =>
        IsPtAssignedToMemberAsync(dbContext, ptId, memberId, ct);

    public Task EnsurePtCanAccessMemberAsync(
        Guid ptId,
        Guid memberId,
        CancellationToken ct = default) =>
        EnsurePtCanAccessMemberAsync(dbContext, ptId, memberId, ct);

    public static async Task<bool> IsPtAssignedToMemberAsync(
        SmartFitnessDbContext dbContext,
        Guid ptId,
        Guid memberId,
        CancellationToken ct = default)
    {
        if (ptId == Guid.Empty || memberId == Guid.Empty)
        {
            return false;
        }

        if (await dbContext.Subscriptions
            .AsNoTracking()
            .AnyAsync(s => s.MemberId == memberId && s.AssignedPtId == ptId, ct))
        {
            return true;
        }

        if (await dbContext.PtBookings
            .AsNoTracking()
            .AnyAsync(b =>
                b.MemberId == memberId &&
                b.PtId == ptId &&
                b.Status != PtBookingStatus.Cancelled &&
                b.Status != PtBookingStatus.ExpiredApproval, ct))
        {
            return true;
        }

        return await dbContext.WorkoutPlans
            .AsNoTracking()
            .AnyAsync(p => p.MemberId == memberId && p.PtId == ptId, ct);
    }

    public static async Task EnsurePtCanAccessMemberAsync(
        SmartFitnessDbContext dbContext,
        Guid ptId,
        Guid memberId,
        CancellationToken ct = default)
    {
        if (!await IsPtAssignedToMemberAsync(dbContext, ptId, memberId, ct))
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn chỉ có quyền truy cập dữ liệu của hội viên được phân công hoặc đang phụ trách.",
                403);
        }
    }
}
