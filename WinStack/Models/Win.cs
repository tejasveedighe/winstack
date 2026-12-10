namespace WinStack.Models;

public sealed class Win : BaseEntity
{
    public const int MaxDescriptionLength = 500;

    public Guid Id { get; init; }
    public required string Description { get; set; }
    public string? Color { get; set; }
    public DateTime CreatedAt { get; init; }

    public Guid StackId { get; set; }

    public Stack? Stack { get; set; }
}
