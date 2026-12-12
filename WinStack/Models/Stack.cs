namespace WinStack.Models;

public sealed class Stack : BaseEntity
{
    public const int MaxNameLength = 100;

    public Guid Id { get; init; }
    public string? UserId { get; set; }
    public string TimeZoneId { get; set; } = "UTC";
    public required string Name { get; set; }
    public DateTime CreatedAt { get; init; }
    public bool IsArchived { get; set; } = false;
    public RollOverPeriod RollOverPeriod { get; set; } = RollOverPeriod.None;
    public Guid ActiveStackVersionId { get; set; }
    public DateTime RollOverAnchor { get; set; }
}
