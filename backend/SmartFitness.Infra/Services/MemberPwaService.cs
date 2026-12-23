using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Notifications;
using SmartFitness.Core.DTOs.Pwa;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class MemberPwaService(
    SmartFitnessDbContext dbContext,
    INotificationService notificationService,
    IFileStorage fileStorage,
    IEventLogService eventLogService,
    IConfiguration configuration,
    IHttpClientFactory? httpClientFactory = null,
    TimeProvider? timeProvider = null) : IMemberPwaService
{
    public const string StravaHttpClientName = "StravaOAuthClient";
    public const int DefaultTargetWaterMl = 2900;
    public const string WaterSourceNoteVi =
        "Mục tiêu nước uống tính theo cân nặng (35 ml/kg, EFSA 2010 / ACSM 2007) cộng bù vận động trong ngày tập.";

    private DateTimeOffset UtcNow => timeProvider?.GetUtcNow() ?? VietnamTime.NowUtc;

    public async Task<DailyWaterSummaryDto> GetWaterSummaryAsync(
        Guid memberId,
        DateOnly? date = null,
        CancellationToken ct = default)
    {
        var targetDate = date ?? VietnamTime.Today;
        var entries = await dbContext.DailyWaterLogs
            .AsNoTracking()
            .Where(w => w.MemberId == memberId && w.LogDate == targetDate)
            .OrderByDescending(w => w.CreatedAt)
            .Select(w => new WaterLogEntryDto(w.Id, w.AmountMl, w.CreatedAt))
            .ToListAsync(ct);

        var targetMl = await ResolveWaterTargetMlAsync(memberId, targetDate, ct);
        var consumedMl = entries.Sum(e => e.AmountMl);
        var reminder = await GetWaterReminderAsync(memberId, ct);

        return new DailyWaterSummaryDto(
            targetDate,
            consumedMl,
            targetMl,
            Math.Max(0, targetMl - consumedMl),
            entries,
            reminder,
            WaterSourceNoteVi);
    }

    public async Task<DailyWaterSummaryDto> AddWaterAsync(
        Guid memberId,
        AddWaterIntakeRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (request.AmountMl < 10 || request.AmountMl > 2000)
        {
            throw new DomainException(
                "INVALID_WATER_AMOUNT",
                "Lượng nước mỗi lần ghi nhận phải từ 10 ml đến 2.000 ml.",
                400);
        }

        var targetDate = request.Date ?? VietnamTime.Today;
        var entry = new DailyWaterLog
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            LogDate = targetDate,
            AmountMl = request.AmountMl,
            CreatedAt = UtcNow
        };

        dbContext.DailyWaterLogs.Add(entry);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: nameof(UserRole.Member),
            action: "WATER_INTAKE_LOGGED",
            entity: "daily_water_logs",
            entityId: entry.Id.ToString("D"),
            metadata: new { amountMl = entry.AmountMl, logDate = targetDate.ToString("yyyy-MM-dd") },
            ipAddress: ipAddress,
            ct: ct);

        return await GetWaterSummaryAsync(memberId, targetDate, ct);
    }

    public async Task<DailyWaterSummaryDto> UndoLastWaterAsync(
        Guid memberId,
        DateOnly? date = null,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var targetDate = date ?? VietnamTime.Today;
        var latest = await dbContext.DailyWaterLogs
            .Where(w => w.MemberId == memberId && w.LogDate == targetDate)
            .OrderByDescending(w => w.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (latest is not null)
        {
            var removedId = latest.Id;
            var removedAmount = latest.AmountMl;
            dbContext.DailyWaterLogs.Remove(latest);
            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: nameof(UserRole.Member),
                action: "WATER_INTAKE_UNDONE",
                entity: "daily_water_logs",
                entityId: removedId.ToString("D"),
                metadata: new { amountMl = removedAmount, logDate = targetDate.ToString("yyyy-MM-dd") },
                ipAddress: ipAddress,
                ct: ct);
        }

        return await GetWaterSummaryAsync(memberId, targetDate, ct);
    }

    public async Task<WaterReminderSettingsDto> GetWaterReminderAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var pref = await dbContext.MemberPwaPreferences
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.MemberId == memberId, ct);

        var pushCount = await dbContext.PushSubscriptionRecords
            .AsNoTracking()
            .CountAsync(s => s.UserId == memberId, ct);

        if (pref is null)
        {
            return new WaterReminderSettingsDto(false, 90, 8, 21, null, pushCount);
        }

        return new WaterReminderSettingsDto(
            pref.WaterReminderEnabled,
            pref.WaterReminderIntervalMinutes,
            pref.WaterReminderStartHour,
            pref.WaterReminderEndHour,
            pref.LastWaterReminderSentAt,
            pushCount);
    }

    public async Task<WaterReminderSettingsDto> UpdateWaterReminderAsync(
        Guid memberId,
        UpdateWaterReminderRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        if (request.IntervalMinutes < 30 || request.IntervalMinutes > 360)
        {
            throw new DomainException(
                "INVALID_REMINDER_INTERVAL",
                "Chu kỳ nhắc uống nước phải từ 30 đến 360 phút.",
                400);
        }

        if (request.StartHour < 0 || request.StartHour > 23 ||
            request.EndHour < 0 || request.EndHour > 23 ||
            request.StartHour >= request.EndHour)
        {
            throw new DomainException(
                "INVALID_REMINDER_HOURS",
                "Khung giờ nhắc uống nước không hợp lệ (giờ bắt đầu phải nhỏ hơn giờ kết thúc).",
                400);
        }

        var pref = await GetOrCreatePreferenceAsync(memberId, ct);
        pref.WaterReminderEnabled = request.Enabled;
        pref.WaterReminderIntervalMinutes = request.IntervalMinutes;
        pref.WaterReminderStartHour = request.StartHour;
        pref.WaterReminderEndHour = request.EndHour;
        pref.UpdatedAt = UtcNow;

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: nameof(UserRole.Member),
            action: "WATER_REMINDER_UPDATED",
            entity: "member_pwa_preferences",
            entityId: memberId.ToString("D"),
            metadata: new
            {
                enabled = pref.WaterReminderEnabled,
                intervalMinutes = pref.WaterReminderIntervalMinutes,
                startHour = pref.WaterReminderStartHour,
                endHour = pref.WaterReminderEndHour
            },
            ipAddress: ipAddress,
            ct: ct);

        return await GetWaterReminderAsync(memberId, ct);
    }

    public async Task<NotificationDto> DispatchWaterReminderNowAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var summary = await GetWaterSummaryAsync(memberId, VietnamTime.Today, ct);
        var viCulture = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
        var exactRemainingMl = summary.RemainingMl.ToString("N0", viCulture);
        var exactRemainingLiters = (summary.RemainingMl / 1000m).ToString("0.###", viCulture);
        var body = summary.RemainingMl > 0
            ? $"Hôm nay bạn còn thiếu {exactRemainingMl} ml ({exactRemainingLiters} L) nước. Hãy uống thêm 250 ml ngay nhé!"
            : "Bạn đã đạt mục tiêu nước hôm nay! Hãy duy trì từng ngụm nhỏ khi tập luyện.";

        var dto = await notificationService.CreateAndDispatchAsync(
            memberId,
            NotificationType.WaterReminder,
            "Nhắc uống nước",
            body,
            deepLink: "/member/nutrition?sheet=water",
            dedupeKey: null,
            ct: ct)
            ?? throw new DomainException(
                "WATER_REMINDER_DISPATCH_FAILED",
                "Không thể gửi thông báo nhắc uống nước từ máy chủ.",
                500);

        var pref = await GetOrCreatePreferenceAsync(memberId, ct);
        pref.LastWaterReminderSentAt = UtcNow;
        pref.UpdatedAt = UtcNow;
        await dbContext.SaveChangesAsync(ct);

        return dto;
    }

    public async Task<MealPhotoUploadResultDto> UploadMealPhotoAsync(
        Guid memberId,
        string fileName,
        long fileSize,
        Stream content,
        string? mealType = null,
        DateOnly? logDate = null,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var headerLen = Math.Min(16, bytes.Length);
        var validated = MediaUploadValidator.ValidateChatImage(
            fileName,
            fileSize > 0 ? fileSize : bytes.Length,
            bytes.AsSpan(0, headerLen));

        var targetDate = logDate ?? VietnamTime.Today;
        var objectKey =
            $"meal-photos/{memberId:N}/{targetDate:yyyy-MM-dd}/{Guid.NewGuid():N}{validated.Extension}";

        buffer.Position = 0;
        await fileStorage.UploadAsync(objectKey, buffer, validated.ContentType, ct);
        var previewUrl = await fileStorage.GetUrlAsync(objectKey, TimeSpan.FromHours(6), ct);
        var uploadedAt = UtcNow;

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: nameof(UserRole.Member),
            action: "MEAL_PHOTO_UPLOADED",
            entity: "meal_photos",
            entityId: objectKey,
            metadata: new
            {
                sizeBytes = bytes.Length,
                contentType = validated.ContentType,
                mealType = mealType?.Trim(),
                logDate = targetDate.ToString("yyyy-MM-dd")
            },
            ipAddress: ipAddress,
            ct: ct);

        return new MealPhotoUploadResultDto(
            objectKey,
            previewUrl,
            bytes.Length,
            validated.ContentType,
            mealType?.Trim(),
            targetDate,
            uploadedAt);
    }

    public async Task<StravaStatusDto> GetStravaStatusAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var pref = await dbContext.MemberPwaPreferences
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.MemberId == memberId, ct);

        var oauthConfigured = IsRealStravaConfigured();

        if (pref is null || !pref.StravaConnected)
        {
            return new StravaStatusDto(false, oauthConfigured, null, null, null, null);
        }

        return new StravaStatusDto(
            true,
            oauthConfigured,
            pref.StravaAthleteId,
            pref.StravaAthleteName,
            pref.StravaMode,
            pref.StravaConnectedAt);
    }

    public StravaAuthorizeUrlDto BuildStravaAuthorizeUrl(
        Guid memberId,
        string redirectUri)
    {
        if (string.IsNullOrWhiteSpace(redirectUri) ||
            !Uri.TryCreate(redirectUri.Trim(), UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            throw new DomainException(
                "INVALID_REDIRECT_URI",
                "Địa chỉ callback OAuth Strava không hợp lệ.",
                400);
        }

        var state = $"sf_{memberId:N}_{UtcNow.ToUnixTimeSeconds()}";
        var clientId = configuration["Strava:ClientId"]?.Trim();

        if (IsRealStravaConfigured() && !string.IsNullOrEmpty(clientId))
        {
            var url =
                "https://www.strava.com/oauth/authorize" +
                $"?client_id={Uri.EscapeDataString(clientId)}" +
                "&response_type=code" +
                $"&redirect_uri={Uri.EscapeDataString(parsed.ToString())}" +
                "&approval_prompt=auto" +
                "&scope=read,activity:read_all" +
                $"&state={Uri.EscapeDataString(state)}";
            return new StravaAuthorizeUrlDto(url, state, false);
        }

        var separator = parsed.Query.Length > 0 ? "&" : "?";
        var sandboxCode = $"strava_sandbox_code_{Guid.NewGuid():N}";
        var sandboxRedirect =
            $"{parsed}{separator}strava_code={Uri.EscapeDataString(sandboxCode)}&state={Uri.EscapeDataString(state)}";

        return new StravaAuthorizeUrlDto(sandboxRedirect, state, true);
    }

    public async Task<StravaStatusDto> ExchangeStravaCodeAsync(
        Guid memberId,
        StravaExchangeRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var code = request.Code?.Trim();
        if (string.IsNullOrEmpty(code))
        {
            throw new DomainException(
                "INVALID_STRAVA_CODE",
                "Thiếu mã ủy quyền OAuth từ Strava.",
                400);
        }

        var pref = await GetOrCreatePreferenceAsync(memberId, ct);
        var nowUtc = UtcNow;

        if (IsRealStravaConfigured() && !code.StartsWith("strava_sandbox_code_", StringComparison.Ordinal))
        {
            var clientId = configuration["Strava:ClientId"]!.Trim();
            var clientSecret = configuration["Strava:ClientSecret"]!.Trim();
            var client = httpClientFactory?.CreateClient(StravaHttpClientName) ?? new HttpClient();

            using var response = await client.PostAsJsonAsync(
                "https://www.strava.com/oauth/token",
                new
                {
                    client_id = clientId,
                    client_secret = clientSecret,
                    code,
                    grant_type = "authorization_code"
                },
                ct);

            if (!response.IsSuccessStatusCode)
            {
                throw new DomainException(
                    "STRAVA_OAUTH_FAILED",
                    "Không thể đổi mã ủy quyền với máy chủ Strava OAuth. Vui lòng thử lại.",
                    502);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            pref.StravaAccessToken = root.TryGetProperty("access_token", out var at) ? at.GetString() : null;
            pref.StravaRefreshToken = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString() : null;
            if (root.TryGetProperty("expires_at", out var exp) && exp.TryGetInt64(out var expUnix))
            {
                pref.StravaTokenExpiresAt = DateTimeOffset.FromUnixTimeSeconds(expUnix);
            }

            if (root.TryGetProperty("athlete", out var athlete))
            {
                pref.StravaAthleteId = athlete.TryGetProperty("id", out var aid) ? aid.ToString() : "strava";
                var first = athlete.TryGetProperty("firstname", out var fn) ? fn.GetString() : "";
                var last = athlete.TryGetProperty("lastname", out var ln) ? ln.GetString() : "";
                pref.StravaAthleteName = $"{first} {last}".Trim();
            }

            pref.StravaMode = "oauth";
        }
        else
        {
            var user = await dbContext.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == memberId, ct);
            pref.StravaAthleteId = $"sbx-{memberId.ToString("N")[..8]}";
            pref.StravaAthleteName = user?.FullName ?? "Strava Athlete";
            pref.StravaAccessToken = null;
            pref.StravaRefreshToken = null;
            pref.StravaTokenExpiresAt = nowUtc.AddHours(6);
            pref.StravaMode = "sandbox-oauth";
        }

        pref.StravaConnected = true;
        pref.StravaConnectedAt = nowUtc;
        pref.UpdatedAt = nowUtc;
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: nameof(UserRole.Member),
            action: "STRAVA_OAUTH_CONNECTED",
            entity: "member_pwa_preferences",
            entityId: memberId.ToString("D"),
            metadata: new
            {
                athleteId = pref.StravaAthleteId,
                mode = pref.StravaMode
            },
            ipAddress: ipAddress,
            ct: ct);

        return await GetStravaStatusAsync(memberId, ct);
    }

    public async Task<StravaStatusDto> DisconnectStravaAsync(
        Guid memberId,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var pref = await dbContext.MemberPwaPreferences
            .FirstOrDefaultAsync(p => p.MemberId == memberId, ct);

        if (pref is not null && pref.StravaConnected)
        {
            pref.StravaConnected = false;
            pref.StravaAthleteId = null;
            pref.StravaAthleteName = null;
            pref.StravaAccessToken = null;
            pref.StravaRefreshToken = null;
            pref.StravaTokenExpiresAt = null;
            pref.StravaConnectedAt = null;
            pref.StravaMode = null;
            pref.UpdatedAt = UtcNow;
            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: nameof(UserRole.Member),
                action: "STRAVA_OAUTH_DISCONNECTED",
                entity: "member_pwa_preferences",
                entityId: memberId.ToString("D"),
                metadata: new { disconnected = true },
                ipAddress: ipAddress,
                ct: ct);
        }

        return await GetStravaStatusAsync(memberId, ct);
    }

    private bool IsRealStravaConfigured()
    {
        var clientId = configuration["Strava:ClientId"]?.Trim();
        var clientSecret = configuration["Strava:ClientSecret"]?.Trim();
        return !string.IsNullOrEmpty(clientId) &&
               !string.Equals(clientId, "CHANGE_ME", StringComparison.OrdinalIgnoreCase) &&
               !string.IsNullOrEmpty(clientSecret) &&
               !string.Equals(clientSecret, "CHANGE_ME", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<int> ResolveWaterTargetMlAsync(
        Guid memberId,
        DateOnly date,
        CancellationToken ct)
    {
        var target = await dbContext.DailyNutritionTargets
            .AsNoTracking()
            .Where(t => t.MemberId == memberId && t.TargetDate == date)
            .Select(t => (int?)t.WaterMl)
            .FirstOrDefaultAsync(ct);

        if (target is > 0)
        {
            return target.Value;
        }

        var weightKg = await dbContext.MemberProfiles
            .AsNoTracking()
            .Where(p => p.UserId == memberId)
            .Select(p => p.WeightKg)
            .FirstOrDefaultAsync(ct);

        if (weightKg is > 0)
        {
            var computed = (int)Math.Round((double)weightKg.Value * 35.0, MidpointRounding.AwayFromZero);
            return Math.Clamp(computed, 1800, 4500);
        }

        return DefaultTargetWaterMl;
    }

    private async Task<MemberPwaPreference> GetOrCreatePreferenceAsync(
        Guid memberId,
        CancellationToken ct)
    {
        var existing = await dbContext.MemberPwaPreferences
            .FirstOrDefaultAsync(p => p.MemberId == memberId, ct);

        if (existing is not null)
        {
            return existing;
        }

        var created = new MemberPwaPreference
        {
            MemberId = memberId,
            WaterReminderEnabled = false,
            WaterReminderIntervalMinutes = 90,
            WaterReminderStartHour = 8,
            WaterReminderEndHour = 21,
            UpdatedAt = UtcNow
        };

        dbContext.MemberPwaPreferences.Add(created);
        return created;
    }
}
