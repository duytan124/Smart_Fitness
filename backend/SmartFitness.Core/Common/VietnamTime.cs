using System.Globalization;

namespace SmartFitness.Core.Common;

public static class VietnamTime
{
    public const string TimeZoneId = "Asia/Ho_Chi_Minh";
    private const string WindowsTimeZoneId = "SE Asia Standard Time";

    private static readonly NumberFormatInfo VndNumberFormat = new()
    {
        NumberGroupSeparator = ".",
        NumberDecimalSeparator = ",",
        NumberDecimalDigits = 0
    };

    public static TimeZoneInfo TimeZone { get; } = ResolveTimeZone();

    public static DateTimeOffset NowUtc => DateTimeOffset.UtcNow;

    public static DateTimeOffset Now => ToVietnamTime(DateTimeOffset.UtcNow);

    public static DateOnly Today => DateOnly.FromDateTime(Now.DateTime);

    public static DateTimeOffset ToVietnamTime(DateTimeOffset utc)
    {
        return TimeZoneInfo.ConvertTime(utc.ToUniversalTime(), TimeZone);
    }

    public static string FormatDate(DateOnly date)
    {
        return date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }

    public static string FormatDate(DateTimeOffset dateTime)
    {
        return ToVietnamTime(dateTime).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }

    public static string FormatTime(TimeOnly time)
    {
        return time.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    public static string FormatTime(DateTimeOffset dateTime)
    {
        return ToVietnamTime(dateTime).ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    public static string FormatVnd(decimal amount)
    {
        var rounded = Math.Round(amount, 0, MidpointRounding.AwayFromZero);
        return $"{rounded.ToString("N0", VndNumberFormat)} VNĐ";
    }

    private static TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById(WindowsTimeZoneId);
        }
    }
}
