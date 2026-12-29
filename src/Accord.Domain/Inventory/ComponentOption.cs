namespace Accord.Domain.Inventory;

public class ComponentOption
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Group { get; set; } = "";
    public string Name { get; set; } = "";
    public short? Behavior { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
