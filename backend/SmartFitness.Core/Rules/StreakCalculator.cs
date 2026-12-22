namespace SmartFitness.Core.Rules;

public sealed record StreakResult(
    int CurrentStreak,
    int LongestStreak,
    DateOnly? LastActiveDate,
    int TotalActiveDays);

/// <summary>
/// Tính chuỗi ngày tập (Streak) theo quy tắc BR-14:
/// nghỉ 1 ngày vẫn giữ nguyên chuỗi (d2 - d1 &lt;= 2), nghỉ từ 2 ngày liên tiếp trở lên
/// (d2 - d1 &gt;= 3 hoặc today - lastActiveDate &gt;= 3) sẽ đặt lại chuỗi về 0/1.
/// </summary>
public static class StreakCalculator
{
    public static StreakResult Calculate(IEnumerable<DateOnly> activeDates, DateOnly todayVietnam)
    {
        ArgumentNullException.ThrowIfNull(activeDates);

        var sortedUnique = activeDates
            .Distinct()
            .OrderBy(d => d)
            .ToArray();

        if (sortedUnique.Length == 0)
        {
            return new StreakResult(
                CurrentStreak: 0,
                LongestStreak: 0,
                LastActiveDate: null,
                TotalActiveDays: 0);
        }

        var longestStreak = 1;
        var currentChain = 1;

        for (var i = 1; i < sortedUnique.Length; i++)
        {
            var gapDays = sortedUnique[i].DayNumber - sortedUnique[i - 1].DayNumber;
            if (gapDays <= 2)
            {
                currentChain += 1;
            }
            else
            {
                currentChain = 1;
            }

            if (currentChain > longestStreak)
            {
                longestStreak = currentChain;
            }
        }

        var lastActiveDate = sortedUnique[^1];
        var daysSinceLastActive = todayVietnam.DayNumber - lastActiveDate.DayNumber;
        var currentStreak = daysSinceLastActive >= 3 ? 0 : currentChain;

        return new StreakResult(
            CurrentStreak: currentStreak,
            LongestStreak: longestStreak,
            LastActiveDate: lastActiveDate,
            TotalActiveDays: sortedUnique.Length);
    }
}
