namespace Accord.Domain.Inventory;

public class TaxonomyPreset
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public bool IsBuiltIn { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class LookupOption
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TaxonomyPresetId { get; set; }
    public short OptionGroup { get; set; }
    public string Code { get; set; } = "";
    public string? Domain { get; set; }
    public string DisplayName { get; set; } = "";
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public class NodeFrameworkTag
{
    public Guid NodeId { get; set; }
    public Guid LookupOptionId { get; set; }
}

public class UiLabelOverride
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TaxonomyPresetId { get; set; }
    public string EntityKey { get; set; } = "";
    public string SingularLabel { get; set; } = "";
    public string PluralLabel { get; set; } = "";
}

public class CustomFieldDefinition : SoftDeletableEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public NodeKind TargetNodeKind { get; set; }
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public short DataType { get; set; }
    public string? OptionsJson { get; set; }
    public string? SectionGroup { get; set; }
    public bool IsRequired { get; set; }
    public bool IsActive { get; set; } = true;
}
