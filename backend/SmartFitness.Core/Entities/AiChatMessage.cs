using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class AiChatMessage
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public AiChatSender Sender { get; set; } = AiChatSender.User;
    public string Content { get; set; } = string.Empty;
    public bool IsFallback { get; set; }
    public bool IsMedicalRefusal { get; set; }
    public string VisibilityTier { get; set; } = "Public";
    public DateTimeOffset CreatedAt { get; set; }

    public User? User { get; set; }
}
