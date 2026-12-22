using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class KnowledgeDoc
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string ContentChunk { get; set; } = string.Empty;
    public KnowledgeVisibility Visibility { get; set; } = KnowledgeVisibility.Public;
    public string TagsJson { get; set; } = "[]";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
