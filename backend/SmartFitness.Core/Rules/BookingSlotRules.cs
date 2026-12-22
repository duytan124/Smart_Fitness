using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Booking;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

/// <summary>
/// Quy tắc thuần túy cho lịch rảnh PT và buổi tập PT cố định 120 phút (BR-15, BR-16, BR-33).
/// Lưu ý (BR-34): Buổi tự tập của hội viên KHÔNG bị giới hạn 120 phút; quy tắc này chỉ áp dụng cho buổi PT.
/// </summary>
public static class BookingSlotRules
{
    public const int FixedSessionMinutes = 120;
    public const int ApprovalCutoffBeforeStartHours = 1;
    public const int ApprovalMaxAgeHours = 24;
    public const int MaxFreeSlotRangeDays = 14;
    public const int DefaultSlotStepMinutes = 60;

    /// <summary>
    /// Tính thời điểm kết thúc cố định của buổi tập PT: StartAt + 120 phút (BR-15).
    /// Buổi tự tập của hội viên không áp dụng giới hạn này (BR-34).
    /// </summary>
    public static DateTimeOffset ComputeEndAt(DateTimeOffset startAt) =>
        startAt.AddMinutes(FixedSessionMinutes);

    /// <summary>
    /// Kiểm tra hai khoảng nửa mở [start, end) có chồng lấp không (BR-16).
    /// Hai ca liền kề [08:00, 10:00) và [10:00, 12:00) trả về false (được phép).
    /// </summary>
    public static bool Overlaps(
        DateTimeOffset startA,
        DateTimeOffset endA,
        DateTimeOffset startB,
        DateTimeOffset endB) =>
        startA < endB && startB < endA;

    /// <summary>
    /// Kiểm tra hai khung giờ trong ngày nửa mở [start, end) có chồng lấp không.
    /// </summary>
    public static bool OverlapsTime(
        TimeOnly startA,
        TimeOnly endA,
        TimeOnly startB,
        TimeOnly endB) =>
        startA < endB && startB < endA;

    /// <summary>
    /// Kiểm tra trạng thái đặt lịch đang chiếm giữ khung giờ của PT/hội viên (BR-16).
    /// </summary>
    public static bool IsSlotBlockingStatus(PtBookingStatus status) =>
        status is PtBookingStatus.Pending or PtBookingStatus.Approved;

    /// <summary>
    /// Chuyển đổi [startAt, endAt) sang giờ Việt Nam (Asia/Ho_Chi_Minh),
    /// yêu cầu cùng ngày Việt Nam và nằm trọn trong một khung rảnh đang hoạt động.
    /// </summary>
    public static bool IsWithinWeeklyAvailability(
        DateTimeOffset startAt,
        DateTimeOffset endAt,
        IEnumerable<PtWeeklyAvailability> availabilities)
    {
        if (endAt <= startAt)
        {
            return false;
        }

        var localStart = VietnamTime.ToVietnamTime(startAt);
        var localEnd = VietnamTime.ToVietnamTime(endAt);

        var startDate = DateOnly.FromDateTime(localStart.DateTime);
        var endDate = DateOnly.FromDateTime(localEnd.DateTime);
        if (startDate != endDate)
        {
            return false;
        }

        var dayOfWeek = (int)localStart.DayOfWeek;
        var startTime = TimeOnly.FromDateTime(localStart.DateTime);
        var endTime = TimeOnly.FromDateTime(localEnd.DateTime);

        return availabilities.Any(a =>
            a.IsActive &&
            a.DayOfWeek == dayOfWeek &&
            a.StartTime <= startTime &&
            endTime <= a.EndTime);
    }

    /// <summary>
    /// Kiểm tra lịch đặt chờ duyệt đã quá hạn theo BR-33:
    /// tự động hết hạn khi trước giờ bắt đầu 1 giờ HOẶC quá 24 giờ kể từ lúc tạo.
    /// </summary>
    public static bool IsApprovalExpired(
        DateTimeOffset startAt,
        DateTimeOffset createdAt,
        DateTimeOffset nowUtc) =>
        nowUtc >= startAt.AddHours(-ApprovalCutoffBeforeStartHours) ||
        nowUtc >= createdAt.AddHours(ApprovalMaxAgeHours);

    /// <summary>
    /// Quy đổi khoảng ngày Việt Nam [fromDate, toDate] sang khoảng nửa mở UTC [fromDate 00:00+07, toDate+1 00:00+07).
    /// </summary>
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) ToVietnamDayRangeUtc(
        DateOnly fromDate,
        DateOnly toDate)
    {
        var startLocalDateTime = fromDate.ToDateTime(TimeOnly.MinValue);
        var endLocalDateTime = toDate.AddDays(1).ToDateTime(TimeOnly.MinValue);

        var startOffset = VietnamTime.TimeZone.GetUtcOffset(startLocalDateTime);
        var endOffset = VietnamTime.TimeZone.GetUtcOffset(endLocalDateTime);

        var startUtc = new DateTimeOffset(startLocalDateTime, startOffset).ToUniversalTime();
        var endUtc = new DateTimeOffset(endLocalDateTime, endOffset).ToUniversalTime();
        return (startUtc, endUtc);
    }

    /// <summary>
    /// Sinh danh sách khung giờ 120 phút khả dụng trong khoảng tối đa 14 ngày.
    /// Loại bỏ các khung giờ trong quá khứ hoặc còn dưới/bằng 1 giờ trước giờ bắt đầu (BR-33).
    /// </summary>
    public static IReadOnlyList<FreeSlotDto> GenerateFreeSlots(
        DateOnly fromDate,
        DateOnly toDate,
        DateTimeOffset nowUtc,
        IEnumerable<PtWeeklyAvailability> availabilities,
        IEnumerable<PtBlockedSlot> blockedSlots,
        IEnumerable<PtBooking> existingBookings,
        int stepMinutes = DefaultSlotStepMinutes)
    {
        if (toDate < fromDate)
        {
            throw new DomainException(
                "DATE_RANGE_INVALID",
                "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.",
                400);
        }

        var totalDays = (toDate.DayNumber - fromDate.DayNumber) + 1;
        if (totalDays > MaxFreeSlotRangeDays)
        {
            throw new DomainException(
                "DATE_RANGE_TOO_LARGE",
                $"Khoảng ngày tra cứu lịch rảnh tối đa là {MaxFreeSlotRangeDays} ngày.",
                400);
        }

        if (stepMinutes <= 0)
        {
            throw new DomainException(
                "STEP_MINUTES_INVALID",
                "Bước thời gian sinh khung giờ phải lớn hơn 0 phút.",
                400);
        }

        var activeWindowsByDay = availabilities
            .Where(a => a.IsActive && a.EndTime > a.StartTime)
            .GroupBy(a => a.DayOfWeek)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(w => w.StartTime).ToList());

        var blockedList = blockedSlots.ToList();
        var blockingBookings = existingBookings
            .Where(b => IsSlotBlockingStatus(b.Status))
            .ToList();

        var earliestBookableStartUtc = nowUtc.ToUniversalTime().AddHours(ApprovalCutoffBeforeStartHours);
        var seenStarts = new HashSet<DateTimeOffset>();
        var slots = new List<FreeSlotDto>();

        for (var offsetDay = 0; offsetDay < totalDays; offsetDay++)
        {
            var currentDate = fromDate.AddDays(offsetDay);
            var dayOfWeek = (int)currentDate.DayOfWeek;
            if (!activeWindowsByDay.TryGetValue(dayOfWeek, out var windows))
            {
                continue;
            }

            var dayLocalMidnight = currentDate.ToDateTime(TimeOnly.MinValue);
            var vnOffset = VietnamTime.TimeZone.GetUtcOffset(dayLocalMidnight);

            foreach (var window in windows)
            {
                var windowStartMinutes = (window.StartTime.Hour * 60) + window.StartTime.Minute;
                var windowEndMinutes = (window.EndTime.Hour * 60) + window.EndTime.Minute;

                for (var startMin = windowStartMinutes;
                     startMin + FixedSessionMinutes <= windowEndMinutes;
                     startMin += stepMinutes)
                {
                    var localStartTime = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(startMin));
                    var localEndTime = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(startMin + FixedSessionMinutes));

                    var startUtc = new DateTimeOffset(currentDate.ToDateTime(localStartTime), vnOffset)
                        .ToUniversalTime();
                    var endUtc = ComputeEndAt(startUtc);

                    if (startUtc <= earliestBookableStartUtc)
                    {
                        continue;
                    }

                    if (blockedList.Any(b => Overlaps(startUtc, endUtc, b.StartAt, b.EndAt)))
                    {
                        continue;
                    }

                    if (blockingBookings.Any(b => Overlaps(startUtc, endUtc, b.StartAt, b.EndAt)))
                    {
                        continue;
                    }

                    if (!seenStarts.Add(startUtc))
                    {
                        continue;
                    }

                    slots.Add(new FreeSlotDto(
                        StartAt: startUtc,
                        EndAt: endUtc,
                        DurationMinutes: FixedSessionMinutes,
                        VietnamDate: currentDate,
                        LocalStartTime: VietnamTime.FormatTime(localStartTime),
                        LocalEndTime: VietnamTime.FormatTime(localEndTime)));
                }
            }
        }

        return slots
            .OrderBy(s => s.StartAt)
            .ToList();
    }
}
