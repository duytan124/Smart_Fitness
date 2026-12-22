using SmartFitness.Core.Common;
using Xunit;

namespace SmartFitness.Tests;

public class VietnamTimeTests
{
    [Fact]
    public void ToVietnamTime_ConvertsUtcToPlusSevenOffset()
    {
        var utc = new DateTimeOffset(2026, 12, 21, 17, 30, 0, TimeSpan.Zero);

        var vietnam = VietnamTime.ToVietnamTime(utc);

        Assert.Equal(TimeSpan.FromHours(7), vietnam.Offset);
        Assert.Equal(2026, vietnam.Year);
        Assert.Equal(12, vietnam.Month);
        Assert.Equal(22, vietnam.Day);
        Assert.Equal(0, vietnam.Hour);
        Assert.Equal(30, vietnam.Minute);
    }

    [Fact]
    public void FormatDate_FormatsDateOnlyAndDateTimeOffsetAsDdMmYyyy()
    {
        var date = new DateOnly(2026, 5, 9);
        var utcLateEvening = new DateTimeOffset(2026, 12, 31, 18, 15, 0, TimeSpan.Zero);

        Assert.Equal("09/05/2026", VietnamTime.FormatDate(date));
        Assert.Equal("01/01/2027", VietnamTime.FormatDate(utcLateEvening));
    }

    [Fact]
    public void FormatTime_FormatsTimeOnlyAndDateTimeOffsetAs24HourHHmm()
    {
        var time = new TimeOnly(21, 5);
        var utcMorning = new DateTimeOffset(2026, 6, 1, 7, 45, 0, TimeSpan.Zero);

        Assert.Equal("21:05", VietnamTime.FormatTime(time));
        Assert.Equal("14:45", VietnamTime.FormatTime(utcMorning));
    }

    [Theory]
    [InlineData(0, "0 VNĐ")]
    [InlineData(500, "500 VNĐ")]
    [InlineData(1500000, "1.500.000 VNĐ")]
    [InlineData(12345678.4, "12.345.678 VNĐ")]
    [InlineData(-250000, "-250.000 VNĐ")]
    public void FormatVnd_FormatsWithDotSeparatorsAndVndSuffix(decimal amount, string expected)
    {
        Assert.Equal(expected, VietnamTime.FormatVnd(amount));
    }

    [Fact]
    public void Now_HasVietnamUtcPlusSevenOffset()
    {
        Assert.Equal(TimeSpan.FromHours(7), VietnamTime.Now.Offset);
        Assert.Equal("Asia/Ho_Chi_Minh", VietnamTime.TimeZoneId);
    }
}
