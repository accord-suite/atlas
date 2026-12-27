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
        return new(presets, options, labels, fields);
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
