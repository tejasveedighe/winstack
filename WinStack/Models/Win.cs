namespace WinStack.Models;

public sealed class Win : BaseEntity
{
    public const int MaxDescriptionLength = 500;

    public Guid Id { get; init; }
    public required string Description { get; set; }
    public string? Color { get; set; }
    public DateTime CreatedAt { get; init; }

    public Guid StackVersionId { get; set; }

    public StackVersion? StackVersion { get; set; }
}
