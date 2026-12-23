namespace SmartFitness.Core.Entities;

public class MemberPwaPreference
{
    public Guid MemberId { get; set; }
    public bool WaterReminderEnabled { get; set; }
    public int WaterReminderIntervalMinutes { get; set; } = 90;
    public int WaterReminderStartHour { get; set; } = 8;
    public int WaterReminderEndHour { get; set; } = 21;
    public DateTimeOffset? LastWaterReminderSentAt { get; set; }

    public bool StravaConnected { get; set; }
    public string? StravaAthleteId { get; set; }
    public string? StravaAthleteName { get; set; }
    public string? StravaAccessToken { get; set; }
    public string? StravaRefreshToken { get; set; }
    public DateTimeOffset? StravaTokenExpiresAt { get; set; }
    public DateTimeOffset? StravaConnectedAt { get; set; }
    public string? StravaMode { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public User Member { get; set; } = null!;
}
