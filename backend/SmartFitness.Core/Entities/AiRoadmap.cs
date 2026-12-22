using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class AiRoadmap
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public AiRoadmapSource GeneratedSource { get; set; } = AiRoadmapSource.TemplateFallback;
    public bool IsUnder18 { get; set; }
    public int DaysPerWeek { get; set; } = 3;
    public string PayloadJson { get; set; } = "{}";
    public string DisclaimerVi { get; set; } = string.Empty;
    public string AiDisclosureVi { get; set; } = string.Empty;
    public string EscalationHintVi { get; set; } = string.Empty;
    public int DroppedUnsafeExerciseCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public User? Member { get; set; }
}
