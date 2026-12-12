namespace WinStack.Models;

public sealed class StackVersion
{
    public Guid Id { get; init; }
    public Guid StackId { get; init; }
    public int VersionNumber { get; init; }
    public DateTime CreatedAt { get; init; }
}
