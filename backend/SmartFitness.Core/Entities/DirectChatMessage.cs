namespace SmartFitness.Core.Entities;

public class DirectChatMessage
{
    public long Id { get; set; }
    public Guid ThreadId { get; set; }
    public Guid SenderId { get; set; }
    public string? Text { get; set; }
    public string? ImageUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public DirectChatThread? Thread { get; set; }
    public User? Sender { get; set; }
}
