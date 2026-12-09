namespace WinStack.Models;

public sealed class RegularWin
{
    public Guid Id { get; init; }
    public required string Description { get; init; }
    public string? Color { get; set; }
}
