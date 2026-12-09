namespace WinStack.Models;

public sealed class Win
{
    public const int MaxDescriptionLength = 500;

    public Guid Id { get; init; }
    public required string Description { get; set; }
    public string? Color { get; set; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; set; }
}
