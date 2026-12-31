using System.Security.Claims;
using System.Net.Mail;
using Accord.Domain.Inventory;
using Accord.Infrastructure.Inventory;
using Accord.Shared.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class InventoryProfileService(
    InventoryDbContext db, NodeAuthorizationService authorization, InventoryMutationLock mutationLock, InventoryAuditService audit)
{
    internal async Task<NodeProfileResponse?> ReadAsync(Guid id, NodeKind kind, CancellationToken cancellationToken)
    {
        if (kind == NodeKind.UserApplication)
        {
            var profile = await db.ApplicationProfiles.AsNoTracking().Where(p => p.NodeId == id)
                .Select(p => new ApplicationProfileData { VendorId = p.VendorId, HasSupportContract = p.HasSupportContract,
                    DeploymentMethod = p.DeploymentMethod, TargetState = p.TargetState, AssessmentScore = p.AssessmentScore,
                    TechnicalFit = p.TechnicalFit, StandardsStatus = p.StandardsStatus, IsCentrallyManaged = p.IsCentrallyManaged,
                    WafEnabled = p.WafEnabled, InternetFacing = p.InternetFacing, DataResidency = p.DataResidency,
                    Rto = p.Rto, Rpo = p.Rpo, TicketCategoryQueue = p.TicketCategoryQueue, SupportTier = p.SupportTier, Aliases = p.Aliases })
                .SingleOrDefaultAsync(cancellationToken);
            return profile is null ? null : new(profile, null, null);
        }
        if (kind == NodeKind.AutomatedProcess)
        {
            var profile = await db.IntegrationProfiles.AsNoTracking().Where(p => p.NodeId == id)
                .Select(p => new IntegrationProfileData { InterfaceType = p.InterfaceType, Direction = p.Direction,
                    Frequency = p.Frequency, Volume = p.Volume, DataFormat = p.DataFormat, AssessmentScore = p.AssessmentScore,
                    SlaWindow = p.SlaWindow }).SingleOrDefaultAsync(cancellationToken);
            return profile is null ? null : new(null, profile, null);
        }
        if (kind == NodeKind.TechComponent)
        {
            var profile = await db.ComponentProfiles.AsNoTracking().Where(p => p.NodeId == id)
                .Select(p => new ComponentProfileData { HostnameOrFqdn = p.HostnameOrFqdn, IpOrSubnet = p.IpOrSubnet,
                    OsPlatform = p.OsPlatform, HostingLocation = p.HostingLocation, PatchWindow = p.PatchWindow,
                    MonitoringUrl = p.MonitoringUrl,
                    TechnologySublayer = (short?)p.TechnologySublayer }).SingleOrDefaultAsync(cancellationToken);
            return profile is null ? null : new(null, null, profile);
        }
        return null;
    }

    public virtual async Task<IReadOnlyList<VendorOption>?> ListVendorsAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (await authorization.ResolveUserIdAsync(principal, cancellationToken) is null) return null;
        return await db.Vendors.AsNoTracking().OrderBy(v => v.Name)
            .Select(v => new VendorOption(v.Id, v.Name)).ToListAsync(cancellationToken);
    }

    public virtual async Task<VendorOption?> GetVendorAsync(ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        if (await authorization.ResolveUserIdAsync(principal, cancellationToken) is null) return null;
        return await db.Vendors.AsNoTracking().Where(v => v.Id == id)
            .Select(v => new VendorOption(v.Id, v.Name)).SingleOrDefaultAsync(cancellationToken);
    }

    public virtual async Task<VendorDetailsResponse?> GetVendorDetailsAsync(
        ClaimsPrincipal principal, Guid id, CancellationToken cancellationToken)
    {
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken)) return null;
        return await db.Vendors.AsNoTracking().Where(v => v.Id == id)
            .Select(v => new VendorDetailsResponse(v.Id, v.Name, v.ContactName, v.ContactEmail, v.Notes, v.RowVersion))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public virtual async Task<InventoryResult> CreateVendorAsync(
        ClaimsPrincipal principal, CreateVendorRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (!ValidVendor(name, request.ContactName, request.ContactEmail))
            return new(InventoryResultCode.Invalid, "Provide a valid vendor name and contact.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        if (await db.Vendors.AnyAsync(v => v.Name == name, cancellationToken))
            return new(InventoryResultCode.Conflict, "A vendor with that name already exists.");
        var vendor = new Vendor { Name = name!, ContactName = request.ContactName, ContactEmail = request.ContactEmail, Notes = request.Notes };
        db.Vendors.Add(vendor);
        await audit.RecordAsync(principal, vendor.Id, "vendor.create", cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success, Id: vendor.Id);
    }

    public virtual async Task<InventoryResult> UpdateVendorAsync(
        ClaimsPrincipal principal, Guid id, UpdateVendorRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (request.RowVersion is null || !ValidVendor(name, request.ContactName, request.ContactEmail))
            return new(InventoryResultCode.Invalid, "Provide a valid vendor name, contact, and version.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        if (!await authorization.IsSystemAdminAsync(principal, cancellationToken))
            return new(InventoryResultCode.Forbidden, "System administrator access is required.");
        var vendor = await db.Vendors.SingleOrDefaultAsync(v => v.Id == id, cancellationToken);
        if (vendor is null) return new(InventoryResultCode.NotFound);
        if (vendor.RowVersion != request.RowVersion)
            return new(InventoryResultCode.Conflict, "This vendor changed. Reload it before saving.");
        if (await db.Vendors.AnyAsync(v => v.Id != id && v.Name == name, cancellationToken))
            return new(InventoryResultCode.Conflict, "A vendor with that name already exists.");
        vendor.Name = name!;
        vendor.ContactName = request.ContactName;
        vendor.ContactEmail = request.ContactEmail;
        vendor.Notes = request.Notes;
        await audit.RecordAsync(principal, id, "vendor.edit", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(InventoryResultCode.Conflict, "This vendor changed. Reload it before saving."); }
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    private static bool ValidVendor(string? name, string? contactName, string? email) =>
        !string.IsNullOrEmpty(name) && name.Length <= 150 && (contactName is null || contactName.Length <= 150) &&
        (string.IsNullOrWhiteSpace(email) || (email.Length <= 256 && MailAddress.TryCreate(email, out _)));

    public virtual async Task<InventoryResult> UpdateAsync(
        ClaimsPrincipal principal, Guid id, UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        if (request.RowVersion is null || request.Profile is null)
            return new(InventoryResultCode.Invalid, "A version and profile are required.");
        var profile = request.Profile;
        if (!ValidScore(profile.Application?.AssessmentScore) || !ValidScore(profile.Integration?.AssessmentScore))
            return new(InventoryResultCode.Invalid, "Assessment score must fit within 999.99 and have at most two decimal places.");
        if (profile.Component?.TechnologySublayer is short sublayer &&
            !Enum.IsDefined(typeof(TechnologySublayer), sublayer))
            return new(InventoryResultCode.Invalid, "Select a valid technology sublayer.");
        await using var transaction = await mutationLock.BeginAsync(cancellationToken);
        var access = await authorization.GetAccessAsync(principal, id, cancellationToken);
        if (access is null) return new(InventoryResultCode.NotFound);
        if (access < NodeAccessLevel.Write) return new(InventoryResultCode.Forbidden, "Write access is required.");
        var node = await db.Nodes.SingleAsync(n => n.Id == id, cancellationToken);
        if (node.RowVersion != request.RowVersion.Value)
            return new(InventoryResultCode.Conflict, "This node changed. Reload it before saving.");
        if (node.NodeKind == NodeKind.UserApplication && profile.Application is { } application &&
            profile.Integration is null && profile.Component is null)
        {
            if (application.VendorId is Guid vendorId && !await db.Vendors.AnyAsync(v => v.Id == vendorId, cancellationToken))
                return new(InventoryResultCode.Invalid, "Select an active vendor.");
            var saved = await db.ApplicationProfiles.SingleOrDefaultAsync(p => p.NodeId == id, cancellationToken);
            if (saved is null) { saved = new ApplicationProfile { NodeId = id }; db.ApplicationProfiles.Add(saved); }
            saved.VendorId = application.VendorId; saved.HasSupportContract = application.HasSupportContract;
            saved.DeploymentMethod = application.DeploymentMethod; saved.TargetState = application.TargetState;
            saved.AssessmentScore = application.AssessmentScore; saved.TechnicalFit = application.TechnicalFit;
            saved.StandardsStatus = application.StandardsStatus; saved.IsCentrallyManaged = application.IsCentrallyManaged;
            saved.WafEnabled = application.WafEnabled; saved.InternetFacing = application.InternetFacing;
            saved.DataResidency = application.DataResidency; saved.Rto = application.Rto; saved.Rpo = application.Rpo;
            saved.TicketCategoryQueue = application.TicketCategoryQueue; saved.SupportTier = application.SupportTier; saved.Aliases = application.Aliases;
        }
        else if (node.NodeKind == NodeKind.AutomatedProcess && profile.Integration is { } integration &&
                 profile.Application is null && profile.Component is null)
        {
            var saved = await db.IntegrationProfiles.SingleOrDefaultAsync(p => p.NodeId == id, cancellationToken);
            if (saved is null) { saved = new IntegrationProfile { NodeId = id }; db.IntegrationProfiles.Add(saved); }
            saved.InterfaceType = integration.InterfaceType; saved.Direction = integration.Direction; saved.Frequency = integration.Frequency;
            saved.Volume = integration.Volume; saved.DataFormat = integration.DataFormat; saved.AssessmentScore = integration.AssessmentScore;
            saved.SlaWindow = integration.SlaWindow;
        }
        else if (node.NodeKind == NodeKind.TechComponent && profile.Component is { } component &&
                 profile.Application is null && profile.Integration is null)
        {
            var saved = await db.ComponentProfiles.SingleOrDefaultAsync(p => p.NodeId == id, cancellationToken);
            if (saved is null) { saved = new ComponentProfile { NodeId = id }; db.ComponentProfiles.Add(saved); }
            saved.HostnameOrFqdn = component.HostnameOrFqdn; saved.IpOrSubnet = component.IpOrSubnet;
            saved.OsPlatform = component.OsPlatform; saved.HostingLocation = component.HostingLocation;
            saved.PatchWindow = component.PatchWindow; saved.MonitoringUrl = component.MonitoringUrl;
            if (component.TechnologySublayerSpecified)
                saved.TechnologySublayer = (TechnologySublayer?)component.TechnologySublayer;
        }
        else return new(InventoryResultCode.Invalid, "The profile must match the node kind.");
        node.UpdatedAt = DateTimeOffset.UtcNow;
        await audit.RecordNodeChangeAsync(principal, node, "node.profile", cancellationToken);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(InventoryResultCode.Conflict, "This node changed. Reload it before saving."); }
        await transaction.CommitAsync(cancellationToken);
        return new(InventoryResultCode.Success);
    }

    private static bool ValidScore(decimal? value) =>
        value is null || (value >= -999.99m && value <= 999.99m && decimal.Round(value.Value, 2) == value);
}
