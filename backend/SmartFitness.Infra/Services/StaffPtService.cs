using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Profiles;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class StaffPtService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService,
    IUserLockCache? userLockCache = null) : IStaffPtService
{
    private const int BcryptWorkFactor = 11;
    private const int MinPasswordLength = 8;

    public async Task<PagedResult<StaffSummaryDto>> ListStaffAsync(
        string? search,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.StaffProfiles
            .AsNoTracking()
            .Include(s => s.User)
            .Where(s => s.User != null && s.User.Role == UserRole.Staff);

        if (isActive.HasValue)
        {
            query = query.Where(s => s.IsActive == isActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(s =>
                s.EmployeeCode.ToLower().Contains(term) ||
                s.User!.FullName.ToLower().Contains(term) ||
                (s.User.Email != null && s.User.Email.ToLower().Contains(term)) ||
                (s.User.Phone != null && s.User.Phone.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(s => s.CreatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(s => new StaffSummaryDto(
                s.UserId,
                s.User!.FullName,
                s.User.Email,
                s.User.Phone,
                s.EmployeeCode,
                s.HiredAt,
                s.IsActive,
                s.User.IsLocked,
                s.CreatedAt,
                s.UpdatedAt))
            .ToListAsync(ct);

        return new PagedResult<StaffSummaryDto>(items, totalCount, safePage, safePageSize);
    }

    public async Task<StaffSummaryDto> CreateStaffAsync(
        CreateStaffRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var (fullName, email, phone) = await ValidateNewUserAccountAsync(
            request.FullName,
            request.Email,
            request.Phone,
            request.Password,
            ct);

        var employeeCode = await ResolveEmployeeCodeAsync(request.EmployeeCode, ct);
        var hiredAt = request.HiredAt ?? VietnamTime.Today;
        var nowUtc = VietnamTime.NowUtc;

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = fullName,
            Email = email,
            Phone = phone,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, workFactor: BcryptWorkFactor),
            Role = UserRole.Staff,
            IsLocked = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var profile = new StaffProfile
        {
            UserId = user.Id,
            EmployeeCode = employeeCode,
            HiredAt = hiredAt,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
            User = user
        };

        dbContext.Users.Add(user);
        dbContext.StaffProfiles.Add(profile);

        await SaveWithUniqueConflictHandlingAsync(email, phone, employeeCode, ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: UserRole.Admin.ToString(),
            action: "STAFF_CREATED",
            entity: "StaffProfile",
            entityId: user.Id.ToString(),
            metadata: new
            {
                employeeCode,
                hiredAt = hiredAt.ToString("yyyy-MM-dd"),
                hasEmail = email is not null,
                hasPhone = phone is not null
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapStaff(profile, user);
    }

    public async Task<StaffSummaryDto> UpdateStaffAsync(
        Guid userId,
        UpdateStaffRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var profile = await dbContext.StaffProfiles
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.UserId == userId && s.User != null && s.User.Role == UserRole.Staff, ct);

        if (profile is null || profile.User is null)
        {
            throw new DomainException("STAFF_NOT_FOUND", "Không tìm thấy nhân viên lễ tân.", 404);
        }

        var nowUtc = VietnamTime.NowUtc;

        if (request.FullName is not null)
        {
            profile.User.FullName = ValidateFullName(request.FullName);
            profile.User.UpdatedAt = nowUtc;
        }

        if (request.HiredAt.HasValue)
        {
            profile.HiredAt = request.HiredAt.Value;
        }

        var wasActive = profile.IsActive;
        if (request.IsActive.HasValue)
        {
            profile.IsActive = request.IsActive.Value;
        }

        var revokedRefreshTokenCount = 0;
        if (request.IsActive == false && (wasActive || profile.User.IsLocked == false))
        {
            var activeTokens = await dbContext.RefreshTokens
                .Where(t => t.UserId == userId && t.RevokedAt == null)
                .ToListAsync(ct);
            foreach (var token in activeTokens)
            {
                token.RevokedAt = nowUtc;
            }
            revokedRefreshTokenCount = activeTokens.Count;
        }

        profile.UpdatedAt = nowUtc;
        await dbContext.SaveChangesAsync(ct);

        if (userLockCache is not null && request.IsActive.HasValue)
        {
            var effectivelyLocked = profile.User.IsLocked || !profile.IsActive;
            await userLockCache.SetUserLockedAsync(userId, effectivelyLocked, ct);
        }

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: UserRole.Admin.ToString(),
            action: "STAFF_UPDATED",
            entity: "StaffProfile",
            entityId: userId.ToString(),
            metadata: new
            {
                employeeCode = profile.EmployeeCode,
                hiredAt = profile.HiredAt.ToString("yyyy-MM-dd"),
                isActive = profile.IsActive,
                revokedRefreshTokenCount
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapStaff(profile, profile.User);
    }

    public async Task<PagedResult<PtSummaryDto>> ListPtsAsync(
        string? search,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.PtProfiles
            .AsNoTracking()
            .Include(p => p.User)
            .Where(p => p.User != null && p.User.Role == UserRole.PT);

        if (isActive.HasValue)
        {
            query = query.Where(p => p.IsActive == isActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(p =>
                p.User!.FullName.ToLower().Contains(term) ||
                (p.User.Email != null && p.User.Email.ToLower().Contains(term)) ||
                (p.User.Phone != null && p.User.Phone.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(p => new PtSummaryDto(
                p.UserId,
                p.User!.FullName,
                p.User.Email,
                p.User.Phone,
                p.Tier.ToString(),
                p.BaseSalaryVnd,
                p.SessionRateVnd,
                p.CommissionPercent,
                p.Bio,
                p.IsActive,
                p.User.IsLocked,
                p.CreatedAt,
                p.UpdatedAt))
            .ToListAsync(ct);

        return new PagedResult<PtSummaryDto>(items, totalCount, safePage, safePageSize);
    }

    public async Task<PtSummaryDto> CreatePtAsync(
        CreatePtRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var (fullName, email, phone) = await ValidateNewUserAccountAsync(
            request.FullName,
            request.Email,
            request.Phone,
            request.Password,
            ct);

        var tier = ParsePtTier(request.Tier);
        ValidateCompensation(request.BaseSalaryVnd, request.SessionRateVnd);

        var commissionPercent = request.CommissionPercent ?? PtCommissionDefaults.DefaultForTier(tier);
        ValidateCommissionPercent(commissionPercent);

        var bio = NormalizeBio(request.Bio);
        var nowUtc = VietnamTime.NowUtc;

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = fullName,
            Email = email,
            Phone = phone,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, workFactor: BcryptWorkFactor),
            Role = UserRole.PT,
            IsLocked = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var profile = new PtProfile
        {
            UserId = user.Id,
            Tier = tier,
            BaseSalaryVnd = Math.Round(request.BaseSalaryVnd, 2, MidpointRounding.AwayFromZero),
            SessionRateVnd = Math.Round(request.SessionRateVnd, 2, MidpointRounding.AwayFromZero),
            CommissionPercent = Math.Round(commissionPercent, 2, MidpointRounding.AwayFromZero),
            Bio = bio,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
            User = user
        };

        dbContext.Users.Add(user);
        dbContext.PtProfiles.Add(profile);

        await SaveWithUniqueConflictHandlingAsync(email, phone, employeeCode: null, ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: UserRole.Admin.ToString(),
            action: "PT_CREATED",
            entity: "PtProfile",
            entityId: user.Id.ToString(),
            metadata: new
            {
                tier = tier.ToString(),
                baseSalaryVnd = profile.BaseSalaryVnd,
                sessionRateVnd = profile.SessionRateVnd,
                commissionPercent = profile.CommissionPercent,
                hasEmail = email is not null,
                hasPhone = phone is not null
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapPt(profile, user);
    }

    public async Task<PtSummaryDto> UpdatePtAsync(
        Guid userId,
        UpdatePtRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var profile = await dbContext.PtProfiles
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.UserId == userId && p.User != null && p.User.Role == UserRole.PT, ct);

        if (profile is null || profile.User is null)
        {
            throw new DomainException("PT_NOT_FOUND", "Không tìm thấy huấn luyện viên PT.", 404);
        }

        var nowUtc = VietnamTime.NowUtc;

        if (request.FullName is not null)
        {
            profile.User.FullName = ValidateFullName(request.FullName);
            profile.User.UpdatedAt = nowUtc;
        }

        if (request.Tier is not null)
        {
            profile.Tier = ParsePtTier(request.Tier);
        }

        if (request.BaseSalaryVnd.HasValue)
        {
            if (request.BaseSalaryVnd.Value < 0)
            {
                throw new DomainException(
                    "INVALID_COMPENSATION",
                    "Lương cơ bản không được nhỏ hơn 0 VNĐ.",
                    400);
            }

            profile.BaseSalaryVnd = Math.Round(request.BaseSalaryVnd.Value, 2, MidpointRounding.AwayFromZero);
        }

        if (request.SessionRateVnd.HasValue)
        {
            if (request.SessionRateVnd.Value < 0)
            {
                throw new DomainException(
                    "INVALID_COMPENSATION",
                    "Đơn giá mỗi ca dạy không được nhỏ hơn 0 VNĐ.",
                    400);
            }

            profile.SessionRateVnd = Math.Round(request.SessionRateVnd.Value, 2, MidpointRounding.AwayFromZero);
        }

        if (request.CommissionPercent.HasValue)
        {
            ValidateCommissionPercent(request.CommissionPercent.Value);
            profile.CommissionPercent = Math.Round(request.CommissionPercent.Value, 2, MidpointRounding.AwayFromZero);
        }

        if (request.Bio is not null)
        {
            profile.Bio = NormalizeBio(request.Bio);
        }

        if (request.IsActive.HasValue)
        {
            profile.IsActive = request.IsActive.Value;
        }

        var revokedRefreshTokenCount = 0;
        if (request.IsActive == false)
        {
            var activeTokens = await dbContext.RefreshTokens
                .Where(t => t.UserId == userId && t.RevokedAt == null)
                .ToListAsync(ct);
            foreach (var token in activeTokens)
            {
                token.RevokedAt = nowUtc;
            }
            revokedRefreshTokenCount = activeTokens.Count;
        }

        profile.UpdatedAt = nowUtc;
        await dbContext.SaveChangesAsync(ct);

        if (userLockCache is not null && request.IsActive.HasValue)
        {
            var effectivelyLocked = profile.User.IsLocked || !profile.IsActive;
            await userLockCache.SetUserLockedAsync(userId, effectivelyLocked, ct);
        }

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: UserRole.Admin.ToString(),
            action: "PT_UPDATED",
            entity: "PtProfile",
            entityId: userId.ToString(),
            metadata: new
            {
                tier = profile.Tier.ToString(),
                baseSalaryVnd = profile.BaseSalaryVnd,
                sessionRateVnd = profile.SessionRateVnd,
                commissionPercent = profile.CommissionPercent,
                isActive = profile.IsActive,
                revokedRefreshTokenCount
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapPt(profile, profile.User);
    }

    public async Task<IReadOnlyList<PublicPtDto>> ListPublicPtsAsync(CancellationToken ct = default)
    {
        return await dbContext.PtProfiles
            .AsNoTracking()
            .Include(p => p.User)
            .Where(p => p.IsActive && p.User != null && p.User.Role == UserRole.PT && !p.User.IsLocked)
            .OrderBy(p => p.User!.FullName)
            .Select(p => new PublicPtDto(
                p.UserId,
                p.User!.FullName,
                p.Tier.ToString(),
                p.Bio,
                p.IsActive))
            .ToListAsync(ct);
    }

    private async Task<(string FullName, string? Email, string? Phone)> ValidateNewUserAccountAsync(
        string? rawFullName,
        string? rawEmail,
        string? rawPhone,
        string? password,
        CancellationToken ct)
    {
        var fullName = ValidateFullName(rawFullName);
        var email = NormalizeEmail(rawEmail);
        var phone = NormalizePhone(rawPhone);

        if (email is null && phone is null)
        {
            throw new DomainException(
                "IDENTIFIER_REQUIRED",
                "Vui lòng cung cấp ít nhất email hoặc số điện thoại.",
                400);
        }

        if (email is not null && !IsValidEmailFormat(email))
        {
            throw new DomainException("INVALID_EMAIL", "Địa chỉ email không hợp lệ.", 400);
        }

        if (phone is not null && phone.Length > 32)
        {
            throw new DomainException("INVALID_PHONE", "Số điện thoại không hợp lệ.", 400);
        }

        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
        {
            throw new DomainException(
                "WEAK_PASSWORD",
                $"Mật khẩu phải có ít nhất {MinPasswordLength} ký tự.",
                400);
        }

        if (email is not null && await dbContext.Users.AnyAsync(u => u.Email == email, ct))
        {
            throw new DomainException("EMAIL_EXISTS", "Email đã được sử dụng.", 409);
        }

        if (phone is not null && await dbContext.Users.AnyAsync(u => u.Phone == phone, ct))
        {
            throw new DomainException("PHONE_EXISTS", "Số điện thoại đã được sử dụng.", 409);
        }

        return (fullName, email, phone);
    }

    private async Task<string> ResolveEmployeeCodeAsync(string? rawEmployeeCode, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(rawEmployeeCode))
        {
            var normalized = rawEmployeeCode.Trim().ToUpperInvariant();
            if (normalized.Length > 32)
            {
                throw new DomainException(
                    "INVALID_EMPLOYEE_CODE",
                    "Mã nhân viên không được vượt quá 32 ký tự.",
                    400);
            }

            var exists = await dbContext.StaffProfiles.AnyAsync(s => s.EmployeeCode == normalized, ct);
            if (exists)
            {
                throw new DomainException("EMPLOYEE_CODE_EXISTS", "Mã nhân viên đã tồn tại.", 409);
            }

            return normalized;
        }

        var datePart = VietnamTime.Today.ToString("yyyyMMdd");
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
            var candidate = $"NV-{datePart}-{suffix}";
            var exists = await dbContext.StaffProfiles.AnyAsync(s => s.EmployeeCode == candidate, ct);
            if (!exists)
            {
                return candidate;
            }
        }

        throw new DomainException(
            "EMPLOYEE_CODE_GENERATION_FAILED",
            "Không thể sinh mã nhân viên tự động. Vui lòng thử lại.",
            500);
    }

    private async Task SaveWithUniqueConflictHandlingAsync(
        string? email,
        string? phone,
        string? employeeCode,
        CancellationToken ct)
    {
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            if (email is not null && await dbContext.Users.AnyAsync(u => u.Email == email, ct))
            {
                throw new DomainException("EMAIL_EXISTS", "Email đã được sử dụng.", 409);
            }

            if (phone is not null && await dbContext.Users.AnyAsync(u => u.Phone == phone, ct))
            {
                throw new DomainException("PHONE_EXISTS", "Số điện thoại đã được sử dụng.", 409);
            }

            if (employeeCode is not null &&
                await dbContext.StaffProfiles.AnyAsync(s => s.EmployeeCode == employeeCode, ct))
            {
                throw new DomainException("EMPLOYEE_CODE_EXISTS", "Mã nhân viên đã tồn tại.", 409);
            }

            throw;
        }
    }

    private static string ValidateFullName(string? rawFullName)
    {
        var fullName = rawFullName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException("INVALID_FULL_NAME", "Vui lòng nhập họ và tên.", 400);
        }

        if (fullName.Length > 150)
        {
            throw new DomainException(
                "INVALID_FULL_NAME",
                "Họ và tên không được vượt quá 150 ký tự.",
                400);
        }

        return fullName;
    }

    private static PtTier ParsePtTier(string? rawTier)
    {
        if (string.IsNullOrWhiteSpace(rawTier) ||
            int.TryParse(rawTier.Trim(), out _) ||
            !Enum.TryParse<PtTier>(rawTier.Trim(), ignoreCase: true, out var tier) ||
            !Enum.IsDefined(tier))
        {
            throw new DomainException(
                "INVALID_PT_TIER",
                "Hạng huấn luyện viên không hợp lệ (chỉ chấp nhận Junior, Senior hoặc Master).",
                400);
        }

        return tier;
    }

    private static void ValidateCompensation(decimal baseSalaryVnd, decimal sessionRateVnd)
    {
        if (baseSalaryVnd < 0)
        {
            throw new DomainException(
                "INVALID_COMPENSATION",
                "Lương cơ bản không được nhỏ hơn 0 VNĐ.",
                400);
        }

        if (sessionRateVnd < 0)
        {
            throw new DomainException(
                "INVALID_COMPENSATION",
                "Đơn giá mỗi ca dạy không được nhỏ hơn 0 VNĐ.",
                400);
        }
    }

    private static void ValidateCommissionPercent(decimal commissionPercent)
    {
        if (commissionPercent < PtCommissionDefaults.MinCommissionPercent ||
            commissionPercent > PtCommissionDefaults.MaxCommissionPercent)
        {
            throw new DomainException(
                "INVALID_COMMISSION_PERCENT",
                "Tỷ lệ hoa hồng phải nằm trong khoảng từ 0% đến 30%.",
                400);
        }
    }

    private static string? NormalizeBio(string? rawBio)
    {
        if (string.IsNullOrWhiteSpace(rawBio))
        {
            return null;
        }

        var trimmed = rawBio.Trim();
        if (trimmed.Length > 1000)
        {
            throw new DomainException(
                "INVALID_BIO",
                "Giới thiệu chuyên môn không được vượt quá 1000 ký tự.",
                400);
        }

        return trimmed;
    }

    private static string? NormalizeEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var stripped = new string(phone.Where(c => !char.IsWhiteSpace(c)).ToArray());
        return string.IsNullOrWhiteSpace(stripped) ? null : stripped;
    }

    private static bool IsValidEmailFormat(string email)
    {
        try
        {
            var address = new MailAddress(email);
            return string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase)
                   && address.Host.Contains('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static StaffSummaryDto MapStaff(StaffProfile profile, User user) => new(
        UserId: profile.UserId,
        FullName: user.FullName,
        Email: user.Email,
        Phone: user.Phone,
        EmployeeCode: profile.EmployeeCode,
        HiredAt: profile.HiredAt,
        IsActive: profile.IsActive,
        IsLocked: user.IsLocked,
        CreatedAt: profile.CreatedAt,
        UpdatedAt: profile.UpdatedAt);

    private static PtSummaryDto MapPt(PtProfile profile, User user) => new(
        UserId: profile.UserId,
        FullName: user.FullName,
        Email: user.Email,
        Phone: user.Phone,
        Tier: profile.Tier.ToString(),
        BaseSalaryVnd: profile.BaseSalaryVnd,
        SessionRateVnd: profile.SessionRateVnd,
        CommissionPercent: profile.CommissionPercent,
        Bio: profile.Bio,
        IsActive: profile.IsActive,
        IsLocked: user.IsLocked,
        CreatedAt: profile.CreatedAt,
        UpdatedAt: profile.UpdatedAt);
}
