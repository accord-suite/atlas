using System.Security.Claims;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class InventoryTaxonomyService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock, InventoryAuditService audit)
{
    public virtual async Task<TaxonomyResponse?> ListAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (await authorization.ResolveUserIdAsync(principal, cancellationToken) is null) return null;
        var presets = await db.TaxonomyPresets.AsNoTracking().OrderBy(p => p.Name)
            .Select(p => new TaxonomyPresetResponse(p.Id, p.Code, p.Name, p.Version, p.IsBuiltIn, p.IsActive))
            .ToListAsync(cancellationToken);
        var options = await (from option in db.LookupOptions.AsNoTracking()
                             join preset in db.TaxonomyPresets.AsNoTracking() on option.TaxonomyPresetId equals preset.Id
                             where preset.IsActive && option.IsActive
                             orderby option.SortOrder, option.DisplayName
                             select new TaxonomyOptionResponse(option.Id, preset.Id, option.OptionGroup, option.Code, option.DisplayName))
            .ToListAsync(cancellationToken);
        var labels = await (from label in db.UiLabelOverrides.AsNoTracking()
                            join preset in db.TaxonomyPresets.AsNoTracking() on label.TaxonomyPresetId equals preset.Id
                            where preset.IsActive
                            select new UiLabelResponse(label.EntityKey, label.SingularLabel, label.PluralLabel))
            .ToListAsync(cancellationToken);
        var fields = await db.CustomFieldDefinitions.AsNoTracking().Where(field => field.IsActive)
            .OrderBy(field => field.SectionGroup).ThenBy(field => field.Label)
            .Select(field => new CustomFieldResponse((short)field.TargetNodeKind, field.Key, field.Label,
                field.DataType, field.OptionsJson, field.SectionGroup, field.IsRequired)).ToListAsync(cancellationToken);
        var componentOptions = await db.ComponentOptions.AsNoTracking()
            .OrderBy(option => option.Group).ThenBy(option => option.SortOrder).ThenBy(option => option.Name)
            .Select(option => new ComponentOptionResponse(option.Id, option.Group, option.Name,
                option.Behavior, option.SortOrder, option.IsActive)).ToListAsync(cancellationToken);
        var hostingRules = await db.HostingTypeRules.AsNoTracking()
            .Select(rule => new HostingTypeRuleResponse(rule.HostTypeId, rule.HostedTypeId))
            .ToListAsync(cancellationToken);
        return new(presets, options, labels, fields, componentOptions, hostingRules);
    }

    public virtual async Task<InventoryResult> SetHostingRuleAsync(
        ClaimsPrincipal principal, HostingTypeRuleResponse request, bool enabled, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        if (request.HostTypeId == Guid.Empty || request.HostedTypeId == Guid.Empty)
            return new(InventoryResultCode.Invalid, "Select both component types.");
        var rule = await db.HostingTypeRules.FindAsync([request.HostTypeId, request.HostedTypeId], cancellationToken);
        if (enabled)
        {
            if (await db.ComponentOptions.CountAsync(option => option.Group == "component_type" &&
                option.IsActive && (option.Id == request.HostTypeId || option.Id == request.HostedTypeId),
                cancellationToken) != (request.HostTypeId == request.HostedTypeId ? 1 : 2))
                return new(InventoryResultCode.Invalid, "Select active component types.");
            if (rule is not null) return new(InventoryResultCode.Conflict, "This hosting rule already exists.");
            db.HostingTypeRules.Add(new HostingTypeRule { HostTypeId = request.HostTypeId, HostedTypeId = request.HostedTypeId });
        }
        else
        {
            if (rule is null) return new(InventoryResultCode.NotFound);
            if (await (from edge in db.DependencyEdges
                       join host in db.Nodes on edge.SourceNodeId equals host.Id
                       join hosted in db.Nodes on edge.TargetNodeId equals hosted.Id
                       where edge.EndedAt == null && edge.RelationshipType == DependencyRelationshipType.HostedOn &&
                           host.ComponentTypeId == request.HostTypeId && hosted.ComponentTypeId == request.HostedTypeId
                       select edge.Id).AnyAsync(cancellationToken))
                return new(InventoryResultCode.Conflict, "Remove existing hosting relationships before removing this rule.");
            db.HostingTypeRules.Remove(rule);
        }
        await audit.RecordAsync(principal, request.HostTypeId, enabled ? "hosting-rule.create" : "hosting-rule.remove",
            cancellationToken, request.HostedTypeId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> SaveComponentOptionAsync(
        ClaimsPrincipal principal, Guid? id, SaveComponentOptionRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        var group = request.Group;
        var validBehavior = group switch
        {
            "kind" => request.Behavior is >= 1 and <= 6,
            "environment" => request.Behavior is >= 1 and <= 4,
            "lifecycle" => request.Behavior is >= 0 and <= 3,
            "component_type" or "management" or "solution_type" or "fit" => request.Behavior is null,
            _ => false
        };
        if (string.IsNullOrEmpty(name) || name.Length > 200 || name.Any(char.IsControl) ||
            !validBehavior || request.SortOrder < 0)
            return new(InventoryResultCode.Invalid, "Provide a valid option name, group, behavior, and sort order.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var option = id is Guid optionId
            ? await db.ComponentOptions.SingleOrDefaultAsync(item => item.Id == optionId, cancellationToken)
            : null;
        if (id is not null && option is null) return new(InventoryResultCode.NotFound);
        if (option is not null && (option.Group != group || option.Behavior != request.Behavior))
            return new(InventoryResultCode.Invalid, "An existing option's group and behavior cannot be changed.");
        var normalizedName = await db.Database.SqlQuery<string>($"""
            SELECT lower(btrim({name})) AS "Value"
            """).SingleAsync(cancellationToken);
        if (await db.ComponentOptions.AnyAsync(item => item.Id != id && item.Group == group &&
            item.Name.Trim().ToLower() == normalizedName, cancellationToken))
            return new(InventoryResultCode.Conflict, "An option with this name already exists in this group.");
        if (id is null && group is "kind" or "environment" &&
            await db.ComponentOptions.AnyAsync(item => item.Group == group && item.Behavior == request.Behavior, cancellationToken))
            return new(InventoryResultCode.Conflict, "This built-in behavior already has an option.");
        if (option is { IsActive: true } && !request.IsActive &&
            !await db.ComponentOptions.AnyAsync(item => item.Id != option.Id && item.Group == group && item.IsActive, cancellationToken))
            return new(InventoryResultCode.Conflict, "At least one option in this group must remain active.");
        if (option is null)
        {
            option = new ComponentOption { Group = group!, Behavior = request.Behavior };
            db.ComponentOptions.Add(option);
        }
        option.Name = name;
        option.SortOrder = request.SortOrder;
        option.IsActive = request.IsActive;
        await audit.RecordAsync(principal, option.Id, id is null ? "component-option.create" : "component-option.edit", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: option.Id);
    }

    internal async Task<List<TaxonomyOptionResponse>> ReadTagsAsync(Guid id, CancellationToken cancellationToken) =>
        await (from tag in db.NodeFrameworkTags.AsNoTracking()
               join option in db.LookupOptions.AsNoTracking() on tag.LookupOptionId equals option.Id
               where tag.NodeId == id orderby option.DisplayName
               select new TaxonomyOptionResponse(option.Id, option.TaxonomyPresetId, option.OptionGroup, option.Code, option.DisplayName))
            .ToListAsync(cancellationToken);

    public virtual async Task<InventoryResult> CreatePresetAsync(
        ClaimsPrincipal principal, CreateTaxonomyPresetRequest request, CancellationToken cancellationToken)
    {
        var code = request.Code?.Trim(); var name = request.Name?.Trim(); var version = request.Version?.Trim();
        if (string.IsNullOrEmpty(code) || code.Length > 50 || string.IsNullOrEmpty(name) || name.Length > 150 ||
            string.IsNullOrEmpty(version) || version.Length > 30)
            return new(InventoryResultCode.Invalid, "Provide a valid preset code, name, and version.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        if (await db.TaxonomyPresets.AnyAsync(p => p.Code == code, cancellationToken))
            return new(InventoryResultCode.Conflict, "A preset with that code already exists.");
        var preset = new TaxonomyPreset { Code = code, Name = name, Version = version,
            IsActive = !await db.TaxonomyPresets.AnyAsync(p => p.IsActive, cancellationToken), CreatedAt = DateTimeOffset.UtcNow };
        db.TaxonomyPresets.Add(preset);
        await audit.RecordAsync(principal, preset.Id, "taxonomy.preset.create", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: preset.Id);
    }

    public virtual async Task<InventoryResult> ActivatePresetAsync(ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var preset = await db.TaxonomyPresets.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (preset is null) return new(InventoryResultCode.NotFound);
        var current = await db.TaxonomyPresets.SingleOrDefaultAsync(p => p.IsActive, cancellationToken);
        if (current is not null && current.Id != id)
        {
            current.IsActive = false;
            await db.SaveChangesAsync(cancellationToken);
        }
        preset.IsActive = true;
        await audit.RecordAsync(principal, id, "taxonomy.preset.activate", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    public virtual async Task<InventoryResult> CreateOptionAsync(
        ClaimsPrincipal principal, Guid presetId, CreateTaxonomyOptionRequest request, CancellationToken cancellationToken)
    {
        var code = request.Code?.Trim(); var name = request.Name?.Trim();
        if (request.OptionGroup is null or < 1 or > 3 || string.IsNullOrEmpty(code) || code.Length > 60 ||
            string.IsNullOrEmpty(name) || name.Length > 200)
            return new(InventoryResultCode.Invalid, "Provide a valid option group, code, and name.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        if (!await db.TaxonomyPresets.AnyAsync(p => p.Id == presetId, cancellationToken))
            return new(InventoryResultCode.NotFound);
        if (await db.LookupOptions.AnyAsync(o => o.TaxonomyPresetId == presetId &&
            o.OptionGroup == request.OptionGroup && o.Code == code, cancellationToken))
            return new(InventoryResultCode.Conflict, "An option with that code already exists in this group.");
        var option = new LookupOption { TaxonomyPresetId = presetId, OptionGroup = request.OptionGroup.Value, Code = code, DisplayName = name };
        db.LookupOptions.Add(option);
        await audit.RecordAsync(principal, option.Id, "taxonomy.option.create", cancellationToken, presetId);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: option.Id);
    }

    public virtual async Task<InventoryResult> SetTagsAsync(
        ClaimsPrincipal principal, Guid id, SetNodeTagsRequest request, CancellationToken cancellationToken)
    {
        if (request.RowVersion is null || request.OptionIds is null || request.OptionIds.Distinct().Count() != request.OptionIds.Count)
            return new(InventoryResultCode.Invalid, "Provide a version and unique tags.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Write) return new(InventoryResultCode.Forbidden, "Write access is required.");
        var node = await db.Nodes.SingleAsync(n => n.Id == id, cancellationToken);
        if (node.RowVersion != request.RowVersion)
            return new(InventoryResultCode.Conflict, "This node changed. Reload it before saving.");
        var activeOptions = from option in db.LookupOptions
                            join preset in db.TaxonomyPresets on option.TaxonomyPresetId equals preset.Id
                            where option.IsActive && preset.IsActive && option.OptionGroup == 2 select option;
        if (await activeOptions.CountAsync(o => request.OptionIds.Contains(o.Id), cancellationToken) != request.OptionIds.Count)
            return new(InventoryResultCode.Invalid, "Select active framework tags.");
        var existing = await (from tag in db.NodeFrameworkTags
                              join option in activeOptions on tag.LookupOptionId equals option.Id
                              where tag.NodeId == id select tag).ToListAsync(cancellationToken);
        foreach (var tag in existing.Where(tag => !request.OptionIds.Contains(tag.LookupOptionId)))
            db.NodeFrameworkTags.Remove(tag);
        foreach (var optionId in request.OptionIds.Where(optionId => !existing.Any(tag => tag.LookupOptionId == optionId)))
            db.NodeFrameworkTags.Add(new NodeFrameworkTag { NodeId = id, LookupOptionId = optionId });
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await audit.RecordAsync(principal, id, "node.tags", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(InventoryResultCode.Conflict, "This node changed. Reload it before saving."); }
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }
}
