using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class CustomizationAdministrationService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock, InventoryAuditService audit)
{
    public virtual async Task<CustomizationAdministrationResponse?> ListAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken)) return null;
        var presets = await db.TaxonomyPresets.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new TaxonomyPresetResponse(item.Id, item.Code, item.Name, item.Version, item.IsBuiltIn, item.IsActive))
            .ToListAsync(cancellationToken);
        var options = await db.LookupOptions.AsNoTracking().OrderBy(item => item.SortOrder).ThenBy(item => item.DisplayName)
            .Select(item => new AdminTaxonomyOption(item.Id, item.TaxonomyPresetId, item.OptionGroup, item.Code,
                item.DisplayName, item.SortOrder, item.IsActive)).ToListAsync(cancellationToken);
        var fields = await db.CustomFieldDefinitions.AsNoTracking().OrderBy(item => item.TargetNodeKind).ThenBy(item => item.Label)
            .Select(item => new AdminCustomField(item.Id, (short)item.TargetNodeKind, item.Key, item.Label, item.DataType,
                item.OptionsJson, item.SectionGroup, item.IsRequired, item.IsActive)).ToListAsync(cancellationToken);
        return new(presets, options, fields);
    }

    public virtual async Task<InventoryResult> SaveFieldAsync(
        ClaimsPrincipal principal, Guid? id, SaveCustomFieldRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var key = request.Key?.Trim();
        var label = request.Label?.Trim();
        var section = string.IsNullOrWhiteSpace(request.SectionGroup) ? null : request.SectionGroup.Trim();
        if (request.TargetNodeKind is not (>= 1 and <= 6))
            return new(InventoryResultCode.Invalid, $"Component kind '{request.TargetNodeKind}' is invalid.");
        if (key is null || !Regex.IsMatch(key, "^[A-Za-z][A-Za-z0-9_]{0,59}$", RegexOptions.CultureInvariant))
            return new(InventoryResultCode.Invalid, $"Custom field key '{request.Key}' must start with a letter and contain only letters, digits or underscores (up to 60 characters).");
        if (string.IsNullOrEmpty(label) || label.Length > 120 || label.Any(char.IsControl))
            return new(InventoryResultCode.Invalid, $"Custom field label '{request.Label}' must be nonempty and at most 120 characters without control characters.");
        if (request.DataType is not (>= 1 and <= 5))
            return new(InventoryResultCode.Invalid, $"Custom field type '{request.DataType}' is invalid.");
        if (request.IsRequired is null || request.IsActive is null)
            return new(InventoryResultCode.Invalid, "Specify both the required and active status of the custom field.");
        if (section is { Length: > 60 } || section?.Any(char.IsControl) == true)
            return new(InventoryResultCode.Invalid, $"Section '{request.SectionGroup}' must be at most 60 characters without control characters.");
        var options = request.Options?.Select(item => item?.Trim() ?? "").ToArray();
        if (request.DataType == 3)
        {
            if (options is not { Length: > 0 })
                return new(InventoryResultCode.Invalid, $"Select field '{key}' requires at least one option.");
            var invalid = options.FirstOrDefault(item => item.Length is 0 or > 200 || item.Any(char.IsControl));
            if (invalid is not null)
                return new(InventoryResultCode.Invalid, $"Option '{invalid}' for field '{key}' must be nonempty and at most 200 characters without control characters.");
            var duplicate = options.GroupBy(item => item, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
            if (duplicate is not null)
                return new(InventoryResultCode.Invalid, $"Option '{duplicate.Key}' is duplicated for field '{key}'.");
        }
        if (request.DataType != 3 && options is { Length: > 0 })
            return new(InventoryResultCode.Invalid, "Only select fields can have options.");
        var field = id is Guid fieldId ? await db.CustomFieldDefinitions.SingleOrDefaultAsync(item => item.Id == fieldId, cancellationToken) : null;
        if (id is not null && field is null) return new(InventoryResultCode.NotFound, $"Custom field ID '{id}' was not found.");
        if (field is not null && request.Expected is null)
            return new(InventoryResultCode.Invalid, "The original custom field values are required when editing.");
        if (field is not null && request.Expected != ToResponse(field))
            return new(InventoryResultCode.Conflict, $"Custom field '{field.Label}' changed. Reload before saving.");
        if (field is not null && ((short)field.TargetNodeKind != request.TargetNodeKind || field.Key != key || field.DataType != request.DataType))
            return new(InventoryResultCode.Invalid, $"The kind, key and type of custom field '{field.Key}' cannot be changed.");
        if (await db.CustomFieldDefinitions.AnyAsync(item => item.Id != id && (short)item.TargetNodeKind == request.TargetNodeKind && item.Key == key, cancellationToken))
            return new(InventoryResultCode.Conflict, $"Custom field key '{key}' already exists for component kind '{request.TargetNodeKind}'.");
        if (field is not null && request.DataType == 3)
        {
            var attributes = await db.Nodes.IgnoreQueryFilters().AsNoTracking().Where(node => node.NodeKind == field.TargetNodeKind)
                .Select(node => node.CustomAttributes).ToListAsync(cancellationToken);
            foreach (var document in attributes)
            {
                if (document.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String &&
                    !options!.Contains(value.GetString(), StringComparer.Ordinal))
                    return new(InventoryResultCode.Conflict, $"Option '{value.GetString()}' is still used by a component and cannot be removed.");
            }
        }
        if (field is null)
        {
            field = new CustomFieldDefinition { TargetNodeKind = (NodeKind)request.TargetNodeKind.Value, Key = key, DataType = request.DataType.Value };
            db.CustomFieldDefinitions.Add(field);
        }
        field.Label = label;
        field.OptionsJson = request.DataType == 3 ? JsonSerializer.Serialize(options) : null;
        field.SectionGroup = section;
        field.IsRequired = request.IsRequired.Value;
        field.IsActive = request.IsActive.Value;
        await audit.RecordAsync(principal, field.Id, id is null ? "custom-field.create" : "custom-field.edit", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: field.Id);
    }

    public virtual async Task<InventoryResult> EditPresetAsync(
        ClaimsPrincipal principal, Guid id, EditTaxonomyPresetRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var preset = await db.TaxonomyPresets.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (preset is null) return new(InventoryResultCode.NotFound, $"Preset ID '{id}' was not found.");
        if (request.Expected is null) return new(InventoryResultCode.Invalid, "The original preset values are required.");
        if (request.Expected != new TaxonomyPresetResponse(preset.Id, preset.Code, preset.Name, preset.Version, preset.IsBuiltIn, preset.IsActive))
            return new(InventoryResultCode.Conflict, $"Preset '{preset.Name}' changed. Reload before saving.");
        var name = request.Name?.Trim();
        var version = request.Version?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 150 || name.Any(char.IsControl))
            return new(InventoryResultCode.Invalid, $"Preset name '{request.Name}' must be nonempty and at most 150 characters.");
        if (string.IsNullOrEmpty(version) || version.Length > 30 || version.Any(char.IsControl))
            return new(InventoryResultCode.Invalid, $"Preset version '{request.Version}' must be nonempty and at most 30 characters.");
        preset.Name = name;
        preset.Version = version;
        await audit.RecordAsync(principal, id, "taxonomy.preset.edit", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: id);
    }

    public virtual async Task<InventoryResult> EditOptionAsync(
        ClaimsPrincipal principal, Guid id, EditTaxonomyOptionRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var option = await db.LookupOptions.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (option is null) return new(InventoryResultCode.NotFound, $"Taxonomy option ID '{id}' was not found.");
        if (request.Expected is null) return new(InventoryResultCode.Invalid, "The original taxonomy option values are required.");
        var current = new AdminTaxonomyOption(option.Id, option.TaxonomyPresetId, option.OptionGroup, option.Code,
            option.DisplayName, option.SortOrder, option.IsActive);
        if (request.Expected != current)
            return new(InventoryResultCode.Conflict, $"Taxonomy option '{option.Code}' changed. Reload before saving.");
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200 || name.Any(char.IsControl))
            return new(InventoryResultCode.Invalid, $"Option name '{request.Name}' must be nonempty and at most 200 characters.");
        if (request.SortOrder is null or < 0)
            return new(InventoryResultCode.Invalid, $"Sort order '{request.SortOrder}' for option '{option.Code}' must be nonnegative.");
        if (request.IsActive is null)
            return new(InventoryResultCode.Invalid, $"Specify whether option '{option.Code}' is active.");
        option.DisplayName = name;
        option.SortOrder = request.SortOrder.Value;
        option.IsActive = request.IsActive.Value;
        await audit.RecordAsync(principal, id, "taxonomy.option.edit", cancellationToken, option.TaxonomyPresetId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: id);
    }

    public virtual async Task<InventoryResult> SaveValuesAsync(
        ClaimsPrincipal principal, Guid nodeId, SetCustomFieldValuesRequest request, CancellationToken cancellationToken)
    {
        if (request.RowVersion is null || request.Values is null)
            return new(InventoryResultCode.Invalid, "A component version and custom field values are required.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, nodeId, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound, $"Component ID '{nodeId}' was not found.");
        if (access < NodeAccessLevel.Write) return new(InventoryResultCode.Forbidden, "Write access is required.");
        var node = await db.Nodes.SingleAsync(item => item.Id == nodeId, cancellationToken);
        if (node.RowVersion != request.RowVersion)
            return new(InventoryResultCode.Conflict, "This component changed. Reload it before saving custom fields.");
        var fields = await db.CustomFieldDefinitions.AsNoTracking()
            .Where(item => item.TargetNodeKind == node.NodeKind && item.IsActive).ToListAsync(cancellationToken);
        var unknown = request.Values.Keys.FirstOrDefault(key => fields.All(field => field.Key != key));
        if (unknown is not null)
            return new(InventoryResultCode.Invalid, $"Custom field key '{unknown}' is not active for this component kind.");
        var attributes = JsonNode.Parse(node.CustomAttributes.RootElement.GetRawText()) as JsonObject
            ?? throw new InvalidOperationException($"Custom attributes for component '{nodeId}' are not an object.");
        foreach (var field in fields)
        {
            if (!request.Values.TryGetValue(field.Key, out var value))
                return new(InventoryResultCode.Invalid, $"Custom field '{field.Label}' ({field.Key}) is missing from the request.");
            var empty = value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ||
                        value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString());
            if (empty)
            {
                if (field.IsRequired) return new(InventoryResultCode.Invalid, $"Custom field '{field.Label}' ({field.Key}) is required.");
                attributes.Remove(field.Key);
                continue;
            }
            var valid = field.DataType switch
            {
                1 => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                2 => value.ValueKind == JsonValueKind.String && value.GetString()!.Length <= 4000,
                3 => value.ValueKind == JsonValueKind.String && field.OptionsJson is not null &&
                     (JsonSerializer.Deserialize<string[]>(field.OptionsJson) ?? []).Contains(value.GetString(), StringComparer.Ordinal),
                4 => value.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                5 => value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out _),
                _ => false
            };
            if (!valid)
                return new(InventoryResultCode.Invalid, $"Value '{value}' is invalid for custom field '{field.Label}' ({field.Key}).");
            attributes[field.Key] = JsonNode.Parse(value.GetRawText());
        }
        node.CustomAttributes = JsonDocument.Parse(attributes.ToJsonString());
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await audit.RecordNodeChangeAsync(principal, node, "node.custom-fields.edit", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(InventoryResultCode.Conflict, "This component changed. Reload it before saving custom fields."); }
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: nodeId);
    }

    private static AdminCustomField ToResponse(CustomFieldDefinition field) =>
        new(field.Id, (short)field.TargetNodeKind, field.Key, field.Label, field.DataType,
            field.OptionsJson, field.SectionGroup, field.IsRequired, field.IsActive);
}
