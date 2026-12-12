namespace WinStack.Models;

public sealed class RegularWin : BaseEntity
{
    public Guid Id { get; init; }
    public string? UserId { get; set; }
    public required string Description { get; init; }
    public string? Color { get; set; }
}
