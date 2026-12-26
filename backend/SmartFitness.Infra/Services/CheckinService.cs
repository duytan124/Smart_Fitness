using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Checkin;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class CheckinService(
    SmartFitnessDbContext dbContext,
    ISubscriptionGateService subscriptionGateService,
    ICheckinTokenStore tokenStore,
    IEventLogService eventLogService,
    QrCheckinOptions qrOptions) : ICheckinService
{
    private const string MembershipInactiveMessage =
        "Gói hội viên chưa kích hoạt, đang bảo lưu hoặc đã hết hạn.";

    public async Task<QrTokenResponse> GenerateMemberQrAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var member = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct)
            ?? throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy tài khoản hội viên.", 404);

        if (member.IsLocked)
        {
            throw new DomainException(
                "ACCOUNT_LOCKED",
                "Tài khoản hội viên đang bị khóa. Vui lòng liên hệ quản trị viên.",
                403);
        }

        var status = await subscriptionGateService.GetMemberStatusAsync(memberId, ct);
        if (status != SubscriptionStatus.Active)
        {
            throw new DomainException(
                "MEMBERSHIP_INACTIVE",
                "Gói hội viên của bạn chưa kích hoạt, đang bảo lưu hoặc đã hết hạn. Vui lòng gia hạn để lấy mã QR check-in.",
                403);
        }

        var nowUtc = VietnamTime.NowUtc;
        var ttlSeconds = DynamicQrSigner.NormalizeTtlSeconds(qrOptions.TtlSeconds);
        var jti = DynamicQrSigner.GenerateJti();
        var shortCode = DynamicQrSigner.GenerateShortCode();
        var signed = DynamicQrSigner.SignToken(memberId, qrOptions.SecretKey, nowUtc, ttlSeconds, jti);

        await tokenStore.StoreAsync(
            signed.Jti,
            shortCode,
            memberId,
            TimeSpan.FromSeconds(signed.TtlSeconds),
            ct);

        return new QrTokenResponse(signed.Token, shortCode, signed.ExpiresAt, signed.TtlSeconds);
    }

    public async Task<CheckinVerifyResult> VerifyQrCheckinAsync(
        Guid staffId,
        string tokenOrCode,
        CancellationToken ct = default,
        string? ipAddress = null)
    {
        var nowUtc = VietnamTime.NowUtc;
        var todayVn = DateOnly.FromDateTime(VietnamTime.ToVietnamTime(nowUtc).DateTime);

        var staffUser = staffId == Guid.Empty
            ? null
            : await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == staffId, ct);
        var actorId = staffUser?.Id;
        var actorRole = staffUser?.Role.ToString() ?? nameof(UserRole.Staff);

        var trimmed = tokenOrCode?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed))
        {
            return await RejectAsync(
                actorId,
                actorRole,
                member: null,
                membershipEndAt: null,
                code: "TOKEN_INVALID",
                message: "Vui lòng quét mã QR hoặc nhập mã check-in ngắn.",
                mode: "empty",
                jti: null,
                todayVn: todayVn,
                nowUtc: nowUtc,
                ipAddress: ipAddress,
                ct: ct);
        }

        var isSignedToken = DynamicQrSigner.IsSignedTokenFormat(trimmed);
        var mode = isSignedToken ? "qr" : "short_code";
        Guid resolvedMemberId;
        string? resolvedJti = null;

        if (isSignedToken)
        {
            var verification = DynamicQrSigner.VerifyToken(trimmed, qrOptions.SecretKey, nowUtc);
            if (verification.Status is QrTokenValidationStatus.InvalidFormat or QrTokenValidationStatus.InvalidSignature)
            {
                var message = verification.Status == QrTokenValidationStatus.InvalidSignature
                    ? "Chữ ký mã QR không hợp lệ hoặc đã bị chỉnh sửa."
                    : "Mã QR không đúng định dạng hợp lệ.";

                return await RejectAsync(
                    actorId,
                    actorRole,
                    member: null,
                    membershipEndAt: null,
                    code: "TOKEN_INVALID",
                    message: message,
                    mode: mode,
                    jti: null,
                    todayVn: todayVn,
                    nowUtc: nowUtc,
                    ipAddress: ipAddress,
                    ct: ct);
            }

            resolvedJti = verification.Jti;

            if (verification.Status == QrTokenValidationStatus.Expired)
            {
                var expiredMember = await LoadMemberSafeAsync(verification.MemberId, ct);
                return await RejectAsync(
                    actorId,
                    actorRole,
                    member: expiredMember,
                    membershipEndAt: null,
                    code: "TOKEN_EXPIRED",
                    message: "Mã QR đã hết hạn. Vui lòng yêu cầu hội viên làm mới mã QR.",
                    mode: mode,
                    jti: resolvedJti,
                    todayVn: todayVn,
                    nowUtc: nowUtc,
                    ipAddress: ipAddress,
                    ct: ct);
            }

            var consumedMemberId = await tokenStore.ConsumeByJtiAsync(verification.Jti!, ct);
            if (!consumedMemberId.HasValue || consumedMemberId.Value != verification.MemberId!.Value)
            {
                var reusedMember = await LoadMemberSafeAsync(verification.MemberId, ct);
                return await RejectAsync(
                    actorId,
                    actorRole,
                    member: reusedMember,
                    membershipEndAt: null,
                    code: "TOKEN_USED_OR_EXPIRED",
                    message: "Mã QR đã được sử dụng hoặc đã hết hạn. Vui lòng yêu cầu hội viên làm mới mã QR.",
                    mode: mode,
                    jti: resolvedJti,
                    todayVn: todayVn,
                    nowUtc: nowUtc,
                    ipAddress: ipAddress,
                    ct: ct);
            }

            resolvedMemberId = consumedMemberId.Value;
        }
        else
        {
            var normalizedShort = DynamicQrSigner.NormalizeShortCode(trimmed);
            if (string.IsNullOrEmpty(normalizedShort))
            {
                return await RejectAsync(
                    actorId,
                    actorRole,
                    member: null,
                    membershipEndAt: null,
                    code: "TOKEN_INVALID",
                    message: "Mã check-in ngắn không đúng định dạng.",
                    mode: mode,
                    jti: null,
                    todayVn: todayVn,
                    nowUtc: nowUtc,
                    ipAddress: ipAddress,
                    ct: ct);
            }

            var consumedMemberId = await tokenStore.ConsumeByShortCodeAsync(normalizedShort, ct);
            if (!consumedMemberId.HasValue)
            {
                return await RejectAsync(
                    actorId,
                    actorRole,
                    member: null,
                    membershipEndAt: null,
                    code: "TOKEN_USED_OR_EXPIRED",
                    message: "Mã check-in ngắn không hợp lệ, đã được sử dụng hoặc đã hết hạn.",
                    mode: mode,
                    jti: null,
                    todayVn: todayVn,
                    nowUtc: nowUtc,
                    ipAddress: ipAddress,
                    ct: ct);
            }

            resolvedMemberId = consumedMemberId.Value;
        }

        var member = await LoadMemberSafeAsync(resolvedMemberId, ct);
        if (member is null)
        {
            return await RejectAsync(
                actorId,
                actorRole,
                member: null,
                membershipEndAt: null,
                code: "MEMBER_NOT_FOUND",
                message: "Không tìm thấy tài khoản hội viên.",
                mode: mode,
                jti: resolvedJti,
                todayVn: todayVn,
                nowUtc: nowUtc,
                ipAddress: ipAddress,
                ct: ct);
        }

        var activeHvEndAt = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s => s.MemberId == member.Id &&
                        s.Kind == SubscriptionKind.Hv &&
                        s.Status == SubscriptionRecordStatus.Active &&
                        s.EndAt > nowUtc)
            .OrderByDescending(s => s.EndAt)
            .Select(s => (DateTimeOffset?)s.EndAt)
            .FirstOrDefaultAsync(ct);

        if (member.IsLocked)
        {
            return await RejectAsync(
                actorId,
                actorRole,
                member: member,
                membershipEndAt: activeHvEndAt,
                code: "ACCOUNT_LOCKED",
                message: "Tài khoản hội viên đang bị khóa. Không thể check-in.",
                mode: mode,
                jti: resolvedJti,
                todayVn: todayVn,
                nowUtc: nowUtc,
                ipAddress: ipAddress,
                ct: ct);
        }

        if (!activeHvEndAt.HasValue)
        {
            return await RejectAsync(
                actorId,
                actorRole,
                member: member,
                membershipEndAt: null,
                code: "MEMBERSHIP_INACTIVE",
                message: MembershipInactiveMessage,
                mode: mode,
                jti: resolvedJti,
                todayVn: todayVn,
                nowUtc: nowUtc,
                ipAddress: ipAddress,
                ct: ct);
        }

        // BR-14: cho phép ra/vào nhiều lần trong ngày nhưng Streak chỉ tính tối đa 1 lần/ngày Việt Nam.
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        CheckinLog log;
        bool isFirstCheckinToday;
        try
        {
            if (isRelational)
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM users WHERE id = {member.Id} FOR UPDATE",
                    ct);
            }

            var hasSuccessToday = await dbContext.CheckinLogs
                .AsNoTracking()
                .AnyAsync(c => c.MemberId == member.Id &&
                               c.Status == CheckinStatus.Success &&
                               c.VietnamDate == todayVn, ct);
            isFirstCheckinToday = !hasSuccessToday;

            log = new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Method = CheckinMethod.Qr,
                StaffId = actorId,
                Status = CheckinStatus.Success,
                RejectReason = null,
                IsFirstCheckinToday = isFirstCheckinToday,
                VietnamDate = todayVn,
                CheckedInAt = nowUtc
            };

            dbContext.CheckinLogs.Add(log);
            await dbContext.SaveChangesAsync(ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(ct);
            }
            throw;
        }

        await eventLogService.LogAsync(
            actorId,
            actorRole,
            "CHECKIN_SUCCESS",
            nameof(CheckinLog),
            log.Id.ToString(),
            new
            {
                memberId = member.Id,
                method = nameof(CheckinMethod.Qr),
                mode,
                jti = resolvedJti,
                isFirstCheckinToday,
                vietnamDate = todayVn.ToString("yyyy-MM-dd")
            },
            ipAddress,
            ct);

        var successMessage = isFirstCheckinToday
            ? "Check-in thành công! Lần đầu hôm nay (+1 Streak)."
            : "Check-in thành công! Hội viên vào lại trong ngày.";

        return new CheckinVerifyResult(
            Allowed: true,
            Status: nameof(CheckinStatus.Success),
            Code: "CHECKIN_SUCCESS",
            Message: successMessage,
            MemberId: member.Id,
            MemberName: member.FullName,
            MembershipEndAt: activeHvEndAt,
            IsFirstCheckinToday: isFirstCheckinToday,
            CheckedInAt: nowUtc);
    }

    public async Task<PagedResult<CheckinLogDto>> ListCheckinLogsAsync(
        DateOnly? date,
        Guid? memberId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.CheckinLogs
            .AsNoTracking()
            .AsQueryable();

        if (date.HasValue)
        {
            var targetDate = date.Value;
            query = query.Where(c => c.VietnamDate == targetDate);
        }

        if (memberId.HasValue && memberId.Value != Guid.Empty)
        {
            var targetMemberId = memberId.Value;
            query = query.Where(c => c.MemberId == targetMemberId);
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(c => c.CheckedInAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(c => new CheckinLogDto(
                c.Id,
                c.MemberId,
                c.Member != null ? c.Member.FullName : string.Empty,
                c.Method.ToString(),
                c.StaffId,
                c.Staff != null ? c.Staff.FullName : null,
                c.Status.ToString(),
                c.RejectReason,
                c.IsFirstCheckinToday,
                c.VietnamDate,
                c.CheckedInAt))
            .ToListAsync(ct);

        return new PagedResult<CheckinLogDto>(items, totalCount, safePage, safePageSize);
    }

    public Task<PagedResult<CheckinLogDto>> ListMemberCheckinsAsync(
        Guid memberId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        return ListCheckinLogsAsync(date: null, memberId: memberId, page: page, pageSize: pageSize, ct: ct);
    }

    private Task<User?> LoadMemberSafeAsync(Guid? memberId, CancellationToken ct)
    {
        if (!memberId.HasValue || memberId.Value == Guid.Empty)
        {
            return Task.FromResult<User?>(null);
        }

        return dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == memberId.Value && u.Role == UserRole.Member, ct);
    }

    private async Task<CheckinVerifyResult> RejectAsync(
        Guid? actorId,
        string actorRole,
        User? member,
        DateTimeOffset? membershipEndAt,
        string code,
        string message,
        string mode,
        string? jti,
        DateOnly todayVn,
        DateTimeOffset nowUtc,
        string? ipAddress,
        CancellationToken ct)
    {
        string? logEntityId = null;

        if (member is not null)
        {
            var rejectReason = code.Length > 256 ? code[..256] : code;
            var log = new CheckinLog
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Method = CheckinMethod.Qr,
                StaffId = actorId,
                Status = CheckinStatus.Rejected,
                RejectReason = rejectReason,
                IsFirstCheckinToday = false,
                VietnamDate = todayVn,
                CheckedInAt = nowUtc
            };

            dbContext.CheckinLogs.Add(log);
            await dbContext.SaveChangesAsync(ct);
            logEntityId = log.Id.ToString();
        }

        // Tuyệt đối không ghi mã QR gốc hoặc mã ngắn vào event_logs.
        await eventLogService.LogAsync(
            actorId,
            actorRole,
            "CHECKIN_REJECTED",
            nameof(CheckinLog),
            logEntityId,
            new
            {
                memberId = member?.Id,
                reason = code,
                mode,
                jti,
                vietnamDate = todayVn.ToString("yyyy-MM-dd")
            },
            ipAddress,
            ct);

        return new CheckinVerifyResult(
            Allowed: false,
            Status: nameof(CheckinStatus.Rejected),
            Code: code,
            Message: message,
            MemberId: member?.Id,
            MemberName: member?.FullName,
            MembershipEndAt: membershipEndAt,
            IsFirstCheckinToday: false,
            CheckedInAt: nowUtc);
    }
}
