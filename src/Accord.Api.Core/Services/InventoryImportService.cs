using System.Security.Claims;
using System.Net.Mail;
using System.Text;
using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class InventoryImportService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock,
    InventoryNodeService nodes, InventoryGraphService graph, InventoryAuditService audit)
{
    public const int MaxBytes = 1_000_000;
    public const int MaxRows = 1000;
    private static readonly string[] Header = ["Name", "Kind", "Component Type", "Org unit", "Owning group",
        "Environment", "Environment Name", "Criticality", "Ownership and Visibility", "Solution Type",
        "Lifecycle Stage", "Description", "Link", "Dependencies", "Documentation", "Tech Contact", "Fit", "Code Repo"];
    private static readonly Dictionary<string, CriticalityTier> Criticalities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tier 1"] = CriticalityTier.Tier1MissionCritical, ["Tier 2"] = CriticalityTier.Tier2High,
        ["Tier 3"] = CriticalityTier.Tier3Moderate, ["Tier 4"] = CriticalityTier.Tier4Low
    };

    private sealed record ParsedRow(int Line, string Name, List<string> Errors, CreateNodeRequest? Request,
        IReadOnlyList<string>? Dependencies = null, string OrgName = "", string GroupName = "");
    private sealed record Validation(List<ParsedRow> Rows, List<OrgUnit> NewOrgUnits)
    {
        public bool CanImport => Rows.Count > 0 && Rows.All(row => row.Errors.Count == 0 && row.Request is not null);
        public InventoryImportResponse Response() =>
            new(Rows.Select(row => new InventoryImportRow(row.Line, row.Name, row.Errors)).ToArray(), CanImport, false,
                NewOrgUnits.Select(org => org.Name).ToArray());
    }

    public virtual async Task<InventoryImportResponse?> ValidateAsync(
        ClaimsPrincipal principal, InventoryImportRequest request, CancellationToken cancellationToken)
    {
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken)) return null;
        return (await ValidateCoreAsync(principal, request.Csv, cancellationToken)).Response();
    }

    public virtual async Task<InventoryImportResponse?> ImportAsync(
        ClaimsPrincipal principal, InventoryImportRequest request, CancellationToken cancellationToken)
    {
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken)) return null;
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken)) return null;
        var validation = await ValidateCoreAsync(principal, request.Csv, cancellationToken);
        if (!validation.CanImport) return validation.Response();
        var confirmed = request.ConfirmedOrgUnits ?? [];
        if (confirmed.Count != validation.NewOrgUnits.Count ||
            !confirmed.ToHashSet(StringComparer.Ordinal).SetEquals(validation.NewOrgUnits.Select(org => org.Name)))
        {
            validation.Rows[0].Errors.Add("The org units requiring creation changed or were not all confirmed. Validate the file again.");
            return validation.Response();
        }
        foreach (var org in validation.NewOrgUnits)
        {
            db.OrgUnits.Add(org);
            await audit.RecordAsync(principal, org.Id, "org-unit.create", cancellationToken);
        }
        var imported = new List<InventoryImportRow>(validation.Rows.Count);
        var created = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var row in validation.Rows)
        {
            var node = await nodes.StageNodeAsync(principal, row.Request!, row.Name, cancellationToken);
            created.Add(row.Name, node.Id);
            imported.Add(new(row.Line, row.Name, [], node.Id));
        }
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException exception) when (InventoryNodeService.IsNameConflict(exception))
        {
            foreach (var row in validation.Rows)
                row.Errors.Add($"Component name '{row.Name}' changed during import. Validate the file again.");
            return validation.Response();
        }
        var dependencyNames = validation.Rows.SelectMany(row => row.Dependencies ?? []).Distinct(StringComparer.Ordinal).ToArray();
        var dependencyKeys = await NormalizeNamesAsync(dependencyNames, cancellationToken);
        var normalized = dependencyNames.Select((name, index) => (name, Key: dependencyKeys[index]))
            .ToDictionary(item => item.name, item => item.Key, StringComparer.Ordinal);
        var providers = await db.Nodes.AsNoTracking().Where(node => dependencyKeys.Contains(node.Name.Trim().ToLower()))
            .Select(node => new { Key = node.Name.Trim().ToLower(), node.Id, node.ComponentTypeId })
            .ToDictionaryAsync(node => node.Key, cancellationToken);
        var hostingDefaults = await HostingDefaultsAsync(cancellationToken);
        foreach (var row in validation.Rows)
        {
            foreach (var name in row.Dependencies ?? [])
            {
                var provider = providers[normalized[name]];
                var relationship = IsHostingDefault(hostingDefaults, provider.ComponentTypeId,
                    row.Request!.ComponentMetadata?.ComponentTypeId)
                    ? DependencyRelationshipType.HostedOn : DependencyRelationshipType.DependsOn;
                var result = await graph.CreateForImportAsync(principal, created[row.Name],
                    new(provider.Id, RelationshipType: (short)relationship), cancellationToken);
                if (result.Code != InventoryResultCode.Success)
                {
                    row.Errors.Add($"Dependency '{name}': {result.Error ?? "Could not be created. Validate the file again."}");
                    return validation.Response();
                }
            }
        }
        await graph.RecomputeStatusesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(imported, false, true, []);
    }

    private async Task<Validation> ValidateCoreAsync(
        ClaimsPrincipal principal, string? csv, CancellationToken cancellationToken)
    {
        var rows = new List<ParsedRow>();
        if (string.IsNullOrWhiteSpace(csv) || Encoding.UTF8.GetByteCount(csv) > MaxBytes)
        {
            rows.Add(new(1, "", ["Upload a non-empty CSV file of at most 1 MB."], null));
            return new(rows, []);
        }

        using var input = new StringReader(csv);
        var line = 0;
        var headerSeen = false;
        var optionRows = await db.ComponentOptions.AsNoTracking().Where(option => option.IsActive).ToListAsync(cancellationToken);
        var optionLookup = optionRows.ToDictionary(option => (option.Group, option.Name.Trim().ToLowerInvariant()));
        while (input.ReadLine() is { } text)
        {
            line++;
            if (!headerSeen) text = text.TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (headerSeen && rows.Count == MaxRows)
            {
                rows.Add(new(line, "", [$"A file may contain at most {MaxRows} rows."], null));
                return new(rows, []);
            }
            var fields = ParseLine(text);
            if (fields is null)
            {
                rows.Add(new(line, "", [$"Malformed CSV row '{text}'. Check quotation marks and columns; fields cannot span lines."], null));
                if (!headerSeen) return new(rows, []);
                continue;
            }
            if (!headerSeen)
            {
                if (fields.Length != Header.Length ||
                    !fields.Select((value, index) => value.Trim()
                        .Equals(Header[index], StringComparison.OrdinalIgnoreCase)).All(match => match))
                {
                    rows.Add(new(line, "", [$"The header '{text}' does not match the template. Download a new template."], null));
                    return new(rows, []);
                }
                headerSeen = true;
                continue;
            }
            var name = fields[0].Trim();
            var errors = new List<string>();
            if (fields.Length != Header.Length)
            {
                rows.Add(new(line, name, [$"Expected 18 columns in the template order; found {fields.Length} in row '{text}'."], null));
                continue;
            }
            if (name.Length is 0 or > 200 || name.Any(char.IsControl))
                errors.Add($"Name '{fields[0]}' is required, must be at most 200 characters, and cannot contain control characters.");
            ComponentOption? Option(string group, int index, bool required)
            {
                var value = fields[index].Trim();
                if (value.Length == 0 && !required) return null;
                if (optionLookup.TryGetValue((group, value.ToLowerInvariant()), out var option)) return option;
                errors.Add($"{Header[index]} '{fields[index]}' must be an active value from the template instructions.");
                return null;
            }
            var kindOption = Option("kind", 1, true);
            var componentType = Option("component_type", 2, true);
            var orgText = fields[3].Trim();
            var groupText = fields[4].Trim();
            var orgOk = orgText.Length is > 0 and <= 200 && !orgText.Any(char.IsControl) && !Guid.TryParse(orgText, out _);
            var groupOk = groupText.Length <= 200 && !groupText.Any(char.IsControl) && !Guid.TryParse(groupText, out _);
            var environmentOption = Option("environment", 5, true);
            var criticalityOk = Criticalities.TryGetValue(fields[7].Trim(), out var criticality);
            var management = Option("management", 8, true);
            var solutionType = Option("solution_type", 9, false);
            var lifecycle = Option("lifecycle", 10, true);
            var fit = Option("fit", 16, false);
            if (!orgOk) errors.Add($"Org unit '{fields[3]}' must be a nonempty name of at most 200 characters, not an ID.");
            if (!groupOk) errors.Add($"Owning group '{fields[4]}' must be a name of at most 200 characters, not an ID.");
            if (!criticalityOk) errors.Add($"Criticality '{fields[7]}' must be a value from the template instructions.");
            if (fields[6].Trim().Length > 50 || fields[6].Any(char.IsControl))
                errors.Add($"Environment Name '{fields[6]}' must be at most 50 characters and contain no control characters.");
            foreach (var index in new[] { 12, 14, 17 })
            {
                var value = fields[index].Trim();
                if (value.Length > 0 && (value.Length > 300 || !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                    uri.Scheme != Uri.UriSchemeHttps))
                    errors.Add($"{Header[index]} '{fields[index]}' must be a valid HTTPS URL of at most 300 characters.");
            }
            var contact = fields[15].Trim();
            if (contact.Length > 0 && (contact.Length > 256 || !MailAddress.TryCreate(contact, out var address) ||
                !string.Equals(contact, address.Address, StringComparison.OrdinalIgnoreCase)))
                errors.Add($"Tech Contact '{fields[15]}' must be a valid email address or team alias.");
            var dependencies = fields[13].Trim().Length == 0 ? [] : fields[13].Split(',').Select(item => item.Trim()).ToArray();
            if (dependencies.Any(string.IsNullOrEmpty)) errors.Add($"Dependencies '{fields[13]}' cannot contain empty names.");
            CreateNodeRequest? request = null;
            if (kindOption?.Behavior is short kindValue && orgOk && groupOk && environmentOption?.Behavior is short environment &&
                criticalityOk && componentType is not null && management is not null && lifecycle?.Behavior is short lifecycleBehavior)
            {
                var kind = (NodeKind)kindValue;
                request = new(name, (short)kind, Guid.Empty, environment, lifecycleBehavior,
                    (short)criticality, null, ComponentMetadata: new(componentType.Id, management.Id, solutionType?.Id,
                        lifecycle.Id, fit?.Id, fields[6].Trim(), contact),
                    Description: fields[11].Trim(), ServiceUrl: fields[12].Trim(),
                    DocumentationUrl: fields[14].Trim(), CodeRepoUrl: fields[17].Trim());
            }
            rows.Add(new(line, name, errors, request, dependencies, orgOk ? orgText : "", groupOk ? groupText : ""));
        }

        if (rows.Count == 0)
            rows.Add(new(1, "", ["The file must contain at least one component row."], null));

        var referenceNames = rows.SelectMany(row => new[] { row.OrgName, row.GroupName })
            .Where(name => name.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var referenceKeys = await NormalizeNamesAsync(referenceNames, cancellationToken);
        var referenceLookup = referenceNames.Select((name, index) => (name, Key: referenceKeys[index]))
            .ToDictionary(item => item.name, item => item.Key, StringComparer.Ordinal);
        var orgMatches = await db.OrgUnits.AsNoTracking().Where(org => referenceKeys.Contains(org.Name.Trim().ToLower()))
            .Select(org => new { org.Id, Key = org.Name.Trim().ToLower() }).ToListAsync(cancellationToken);
        var groupMatches = await db.Groups.AsNoTracking().Where(group => referenceKeys.Contains(group.Name.Trim().ToLower()))
            .Select(group => new { group.Id, group.OrgUnitId, Key = group.Name.Trim().ToLower() }).ToListAsync(cancellationToken);
        var newOrgs = new Dictionary<string, OrgUnit>(StringComparer.Ordinal);
        var permissions = new Dictionary<(Guid OrgId, Guid? GroupId, ArchitectureLayer Layer), bool>();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.OrgName.Length == 0) continue;
            var orgKey = referenceLookup[row.OrgName];
            var matchingOrgs = orgMatches.Where(org => org.Key == orgKey).ToArray();
            if (matchingOrgs.Length > 1)
            {
                row.Errors.Add($"Org unit name '{row.OrgName}' matches multiple org units. Rename them before importing.");
                continue;
            }
            var isNew = matchingOrgs.Length == 0;
            if (isNew && !newOrgs.ContainsKey(orgKey)) newOrgs.Add(orgKey, new OrgUnit { Name = row.OrgName });
            var orgId = isNew ? newOrgs[orgKey].Id : matchingOrgs[0].Id;
            Guid? groupId = null;
            if (row.GroupName.Length > 0)
            {
                var matchingGroups = groupMatches.Where(group => group.OrgUnitId == orgId && group.Key == referenceLookup[row.GroupName]).ToArray();
                if (matchingGroups.Length == 0)
                    row.Errors.Add($"Owning group '{row.GroupName}' was not found in org unit '{row.OrgName}'. Create it first or leave the group blank.");
                else if (matchingGroups.Length > 1)
                    row.Errors.Add($"Owning group '{row.GroupName}' matches multiple groups in org unit '{row.OrgName}'. Rename them before importing.");
                else groupId = matchingGroups[0].Id;
            }
            if (row.Request is null) continue;
            var resolved = row.Request with { OrgUnitId = orgId, OwnerGroupId = groupId };
            rows[index] = row with { Request = resolved };
            if (!isNew && (row.GroupName.Length == 0 || groupId is not null))
            {
                var key = (orgId, groupId, InventoryNodeService.LayerFor((NodeKind)resolved.NodeKind));
                if (!permissions.TryGetValue(key, out var allowed))
                {
                    allowed = await authorization.CanCreateAsync(principal, key.orgId, key.groupId, key.Item3, cancellationToken);
                    permissions.Add(key, allowed);
                }
                if (!allowed)
                    row.Errors.Add($"The current account cannot create kind '{resolved.NodeKind}' for org unit '{row.OrgName}' and owning group '{row.GroupName}'.");
            }
        }

        var namedRows = rows.Where(row => row.Name.Length is > 0 and <= 200 && !row.Name.Any(char.IsControl)).ToArray();
        var dependencyNames = rows.SelectMany(row => row.Dependencies ?? []).Distinct(StringComparer.Ordinal).ToArray();
        var allNames = namedRows.Select(row => row.Name).Concat(dependencyNames).Distinct(StringComparer.Ordinal).ToArray();
        var allKeys = await NormalizeNamesAsync(allNames, cancellationToken);
        var normalized = allNames.Select((name, index) => (name, Key: allKeys[index]))
            .ToDictionary(item => item.name, item => item.Key, StringComparer.Ordinal);
        if (namedRows.Length > 0)
        {
            var keys = namedRows.Select(row => normalized[row.Name]).ToArray();
            var duplicates = keys.GroupBy(key => key, StringComparer.Ordinal).Where(group => group.Count() > 1)
                .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            var existing = await db.Nodes.AsNoTracking().Where(node => keys.Contains(node.Name.Trim().ToLower()))
                .Select(node => node.Name.Trim().ToLower()).ToHashSetAsync(cancellationToken);
            for (var index = 0; index < namedRows.Length; index++)
            {
                if (duplicates.Contains(keys[index])) namedRows[index].Errors.Add($"Name '{namedRows[index].Name}' is duplicated in this file.");
                if (existing.Contains(keys[index])) namedRows[index].Errors.Add($"Name '{namedRows[index].Name}' already exists.");
            }
        }
        var fileNodes = new Dictionary<string, ParsedRow>(StringComparer.Ordinal);
        foreach (var row in namedRows) fileNodes.TryAdd(normalized[row.Name], row);
        var normalizedDependencies = dependencyNames.Select(name => normalized[name]).Distinct(StringComparer.Ordinal).ToArray();
        var existingNodes = await db.Nodes.AsNoTracking().Where(node => normalizedDependencies.Contains(node.Name.Trim().ToLower()))
            .Select(node => new { Key = node.Name.Trim().ToLower(), node.ArchitectureLayer, node.ComponentTypeId }).ToListAsync(cancellationToken);
        var existingByName = existingNodes.ToDictionary(node => node.Key, StringComparer.Ordinal);
        var hostingDefaults = await HostingDefaultsAsync(cancellationToken);
        foreach (var row in rows.Where(row => row.Request is not null))
        {
            var consumerLayer = InventoryNodeService.LayerFor((NodeKind)row.Request!.NodeKind);
            var keys = (row.Dependencies ?? []).Select(name => normalized[name]).ToArray();
            var duplicateKeys = keys.GroupBy(key => key, StringComparer.Ordinal).Where(group => group.Count() > 1)
                .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var dependency in (row.Dependencies ?? []).Where(name => duplicateKeys.Contains(normalized[name])).Distinct(StringComparer.Ordinal))
                row.Errors.Add($"Dependency '{dependency}' is duplicated.");
            foreach (var dependency in row.Dependencies ?? [])
            {
                var key = normalized[dependency];
                if (fileNodes.TryGetValue(key, out var provider))
                {
                    if (provider.Request is null) { row.Errors.Add($"Dependency '{dependency}' is not a valid component row."); continue; }
                    if (!IsHostingDefault(hostingDefaults, provider.Request.ComponentMetadata?.ComponentTypeId,
                            row.Request.ComponentMetadata?.ComponentTypeId) &&
                        InventoryNodeService.LayerFor((NodeKind)provider.Request.NodeKind) > consumerLayer)
                        row.Errors.Add($"Dependency '{dependency}' is in a higher architecture layer.");
                }
                else if (existingByName.TryGetValue(key, out var existing))
                {
                    if (!IsHostingDefault(hostingDefaults, existing.ComponentTypeId, row.Request.ComponentMetadata?.ComponentTypeId) &&
                        existing.ArchitectureLayer > consumerLayer)
                        row.Errors.Add($"Dependency '{dependency}' is in a higher architecture layer.");
                }
                else row.Errors.Add($"Dependency '{dependency}' does not match a component in the file or inventory.");
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>(keys);
            while (pending.TryPop(out var dependency))
            {
                if (normalized.TryGetValue(row.Name, out var nodeKey) && dependency == nodeKey)
                {
                    row.Errors.Add($"Dependencies '{string.Join(", ", row.Dependencies ?? [])}' would create a cycle involving '{row.Name}'.");
                    break;
                }
                if (seen.Add(dependency) && fileNodes.TryGetValue(dependency, out var upstream))
                    foreach (var next in upstream.Dependencies ?? []) pending.Push(normalized[next]);
            }
        }
        return new(rows, newOrgs.Values.OrderBy(org => org.Name, StringComparer.Ordinal).ToList());
    }

    private async Task<HashSet<(Guid Host, Guid Hosted)>> HostingDefaultsAsync(CancellationToken cancellationToken) =>
        (await db.HostingTypeRules.AsNoTracking().ToListAsync(cancellationToken))
            .Select(rule => (rule.HostTypeId, rule.HostedTypeId)).ToHashSet();

    private static bool IsHostingDefault(HashSet<(Guid Host, Guid Hosted)> defaults, Guid? host, Guid? hosted) =>
        host is Guid hostId && hosted is Guid hostedId && defaults.Contains((hostId, hostedId));

    private Task<string[]> NormalizeNamesAsync(string[] names, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<string>($"""
            SELECT lower(btrim(value)) AS "Value" FROM unnest({names}) WITH ORDINALITY AS input(value, position)
            ORDER BY position
            """).ToArrayAsync(cancellationToken);

    private static string[]? ParseLine(string line)
    {
        var fields = new List<string>();
        var value = new StringBuilder();
        var quoted = false;
        var closedQuote = false;
        var atStart = true;
        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (quoted)
            {
                if (character != '"') value.Append(character);
                else if (index + 1 < line.Length && line[index + 1] == '"')
                {
                    value.Append('"');
                    index++;
                }
                else { quoted = false; closedQuote = true; }
            }
            else if (character == ',')
            {
                fields.Add(value.ToString());
                value.Clear();
                closedQuote = false;
                atStart = true;
            }
            else if (closedQuote) return null;
            else if (character == '"')
            {
                if (!atStart) return null;
                quoted = true;
                atStart = false;
            }
            else
            {
                value.Append(character);
                atStart = false;
            }
        }
        if (quoted) return null;
        fields.Add(value.ToString());
        return fields.ToArray();
    }
}
