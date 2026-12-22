using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Auth;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class MemberAccountService(
    SmartFitnessDbContext dbContext,
    IUserLockCache userLockCache,
    IEventLogService eventLogService,
    IEnumerable<IMemberLockHook> memberLockHooks) : IMemberAccountService
{
    public async Task<PagedResult<MemberSummaryDto>> ListMembersAsync(
        string? search,
        bool? isLocked,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Member);

        if (isLocked.HasValue)
        {
            query = query.Where(u => u.IsLocked == isLocked.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(u =>
                u.FullName.ToLower().Contains(term) ||
                (u.Email != null && u.Email.ToLower().Contains(term)) ||
                (u.Phone != null && u.Phone.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(u => new MemberSummaryDto(
                u.Id,
                u.FullName,
                u.Email,
                u.Phone,
                u.IsLocked,
                u.LockedReason,
                u.LockedAt,
                u.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<MemberSummaryDto>(items, totalCount, safePage, safePageSize);
    }

    public async Task<MemberSummaryDto> LockAsync(
        Guid memberId,
        string reason,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var trimmedReason = reason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedReason))
        {
            throw new DomainException(
                "LOCK_REASON_REQUIRED",
                "Vui lòng nhập lý do khóa tài khoản.",
                400);
        }

        if (trimmedReason.Length > 500)
        {
            throw new DomainException(
                "LOCK_REASON_TOO_LONG",
                "Lý do khóa tài khoản không được vượt quá 500 ký tự.",
                400);
        }

        var member = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct);

        if (member is null)
        {
            throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy hội viên.", 404);
        }

        if (member.IsLocked)
        {
            throw new DomainException(
                "MEMBER_ALREADY_LOCKED",
                "Tài khoản hội viên đã ở trạng thái bị khóa.",
                409);
        }

        var nowUtc = VietnamTime.NowUtc;
        // Lưu ý: Khóa tài khoản tuyệt đối không thay đổi trạng thái gói tập hay bảo lưu.
        member.IsLocked = true;
        member.LockedReason = trimmedReason;
        member.LockedAt = nowUtc;
        member.UpdatedAt = nowUtc;

        var activeTokens = await dbContext.RefreshTokens
            .Where(t => t.UserId == member.Id && t.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = nowUtc;
        }

        await dbContext.SaveChangesAsync(ct);
        await userLockCache.SetUserLockedAsync(member.Id, true, ct);

        foreach (var hook in memberLockHooks)
        {
            await hook.OnMemberLockedAsync(member.Id, trimmedReason, ct);
        }

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: UserRole.Admin.ToString(),
            action: "MEMBER_LOCKED",
            entity: "User",
            entityId: member.Id.ToString(),
            metadata: new
            {
                reason = trimmedReason,
                revokedRefreshTokenCount = activeTokens.Count
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapSummary(member);
    }

    public async Task<MemberSummaryDto> UnlockAsync(
        Guid memberId,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var member = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct);

        if (member is null)
        {
            throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy hội viên.", 404);
        }

        var previousReason = member.LockedReason;
        var nowUtc = VietnamTime.NowUtc;
        member.IsLocked = false;
        member.LockedReason = null;
        member.LockedAt = null;
        member.UpdatedAt = nowUtc;

        await dbContext.SaveChangesAsync(ct);
        await userLockCache.SetUserLockedAsync(member.Id, false, ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: UserRole.Admin.ToString(),
            action: "MEMBER_UNLOCKED",
            entity: "User",
            entityId: member.Id.ToString(),
            metadata: new
            {
                previousReason
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapSummary(member);
    }

    private static MemberSummaryDto MapSummary(User user) => new(
        Id: user.Id,
        FullName: user.FullName,
        Email: user.Email,
        Phone: user.Phone,
        IsLocked: user.IsLocked,
        LockedReason: user.LockedReason,
        LockedAt: user.LockedAt,
        CreatedAt: user.CreatedAt);
}
