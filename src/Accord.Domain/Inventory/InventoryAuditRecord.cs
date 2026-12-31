namespace Accord.Domain.Inventory;

public class InventoryAuditRecord
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ActorUserId { get; set; }
    public string? ActorRole { get; set; }
    public Guid TargetId { get; set; }
    public Guid? RelatedId { get; set; }
    public string Action { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
