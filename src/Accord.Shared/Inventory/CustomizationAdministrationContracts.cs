using System.Text.Json;

namespace Accord.Shared.Inventory;

public sealed record AdminCustomField(
    Guid Id, short TargetNodeKind, string Key, string Label, short DataType,
    string? OptionsJson, string? SectionGroup, bool IsRequired, bool IsActive);
public sealed record AdminTaxonomyOption(
    Guid Id, Guid PresetId, short OptionGroup, string Code, string Name, int SortOrder, bool IsActive);
public sealed record CustomizationAdministrationResponse(
    IReadOnlyList<TaxonomyPresetResponse> Presets, IReadOnlyList<AdminTaxonomyOption> Options,
    IReadOnlyList<AdminCustomField> Fields);
public sealed record CustomizationIdResponse(Guid Id);
public sealed record SaveCustomFieldRequest(
    short? TargetNodeKind, string? Key, string? Label, short? DataType, IReadOnlyList<string>? Options,
    string? SectionGroup, bool? IsRequired, bool? IsActive, AdminCustomField? Expected);
public sealed record EditTaxonomyPresetRequest(string? Name, string? Version, TaxonomyPresetResponse? Expected);
public sealed record EditTaxonomyOptionRequest(string? Name, int? SortOrder, bool? IsActive, AdminTaxonomyOption? Expected);
public sealed record SetCustomFieldValuesRequest(uint? RowVersion, IReadOnlyDictionary<string, JsonElement>? Values);
