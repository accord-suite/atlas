using Accord.Domain;
using Accord.Domain.Inventory;
using Accord.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accord.Infrastructure.Inventory;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<Node> Nodes => Set<Node>();
    public DbSet<ComponentOption> ComponentOptions => Set<ComponentOption>();
    public DbSet<HostingTypeRule> HostingTypeRules => Set<HostingTypeRule>();
    public DbSet<DependencyEdge> DependencyEdges => Set<DependencyEdge>();
    public DbSet<NodeStatus> NodeStatuses => Set<NodeStatus>();
    public DbSet<OrgUnit> OrgUnits => Set<OrgUnit>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();
    public DbSet<NodeOwner> NodeOwners => Set<NodeOwner>();
    public DbSet<NodeGroupPermission> NodeGroupPermissions => Set<NodeGroupPermission>();
    public DbSet<InventoryAuditRecord> InventoryAuditRecords => Set<InventoryAuditRecord>();
    public DbSet<AttestationCampaign> AttestationCampaigns => Set<AttestationCampaign>();
    public DbSet<AttestationReview> AttestationReviews => Set<AttestationReview>();
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<ApplicationProfile> ApplicationProfiles => Set<ApplicationProfile>();
    public DbSet<IntegrationProfile> IntegrationProfiles => Set<IntegrationProfile>();
    public DbSet<ComponentProfile> ComponentProfiles => Set<ComponentProfile>();
    public DbSet<TaxonomyPreset> TaxonomyPresets => Set<TaxonomyPreset>();
    public DbSet<LookupOption> LookupOptions => Set<LookupOption>();
    public DbSet<NodeFrameworkTag> NodeFrameworkTags => Set<NodeFrameworkTag>();
    public DbSet<UiLabelOverride> UiLabelOverrides => Set<UiLabelOverride>();
    public DbSet<CustomFieldDefinition> CustomFieldDefinitions => Set<CustomFieldDefinition>();
    public DbSet<Outage> Outages => Set<Outage>();
    public DbSet<OutageComponent> OutageComponents => Set<OutageComponent>();
    public DbSet<OutageUpdate> OutageUpdates => Set<OutageUpdate>();
    public DbSet<OutageImpactSnapshot> OutageImpactSnapshots => Set<OutageImpactSnapshot>();
    public DbSet<OutageHealthCheckRequest> OutageHealthCheckRequests => Set<OutageHealthCheckRequest>();
    public DbSet<OutageHealthCheckResponse> OutageHealthCheckResponses => Set<OutageHealthCheckResponse>();
    public DbSet<DispatchControlRecord> DispatchControlRecords => Set<DispatchControlRecord>();
    public DbSet<NodeNotificationSubscription> NodeNotificationSubscriptions => Set<NodeNotificationSubscription>();
    public DbSet<OutageMute> OutageMutes => Set<OutageMute>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RejectHardDeletes();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RejectHardDeletes();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void RejectHardDeletes()
    {
        if (ChangeTracker.Entries().Any(entry => entry.State == EntityState.Deleted && entry.Entity is SoftDeletableEntity))
            throw new InvalidOperationException("Inventory records must be soft-deleted.");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventoryDbContext).Assembly);
        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys()))
            foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
    }
}

public sealed class InventoryDbContextFactory : IDesignTimeDbContextFactory<InventoryDbContext>
{
    public InventoryDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseNpgsql("Host=localhost;Database=accord_design;Username=accord_design")
            .Options;
        return new InventoryDbContext(options);
    }
}

internal static class InventoryMapping
{
    public static void ConfigureSoftDelete<TEntity>(EntityTypeBuilder<TEntity> entity)
        where TEntity : SoftDeletableEntity
    {
        entity.HasBaseType((Type?)null);
        entity.Property(item => item.DeletedAt).HasColumnName("deleted_at");
        entity.Property(item => item.DeletedByUserId).HasColumnName("deleted_by_user_id");
        entity.HasOne<User>().WithMany().HasForeignKey(item => item.DeletedByUserId);
        entity.HasQueryFilter(item => item.DeletedAt == null);
    }
}

internal sealed class NodeConfiguration : IEntityTypeConfiguration<Node>
{
    public void Configure(EntityTypeBuilder<Node> entity)
    {
        entity.ToTable("nodes", table =>
        {
            table.HasCheckConstraint("ck_nodes_name", "length(trim(name)) > 0");
            table.HasCheckConstraint("ck_nodes_layer_kind", "(architecture_layer = 1 AND node_kind = 1) OR (architecture_layer = 2 AND node_kind IN (2, 3, 4)) OR (architecture_layer = 3 AND node_kind IN (5, 6))");
            table.HasCheckConstraint("ck_nodes_environment", "environment BETWEEN 1 AND 4");
            table.HasCheckConstraint("ck_nodes_lifecycle", "lifecycle_stage BETWEEN 0 AND 3");
            table.HasCheckConstraint("ck_nodes_criticality", "criticality_tier BETWEEN 1 AND 4");
            table.HasCheckConstraint("ck_nodes_visibility", "visibility_tier BETWEEN 0 AND 2");
            table.HasCheckConstraint("ck_nodes_classification", "data_classification IS NULL OR data_classification BETWEEN 0 AND 3");
            table.HasCheckConstraint("ck_nodes_custom_attributes", "jsonb_typeof(custom_attributes) = 'object'");
        });
        InventoryMapping.ConfigureSoftDelete(entity);
        entity.HasKey(node => node.Id);
        entity.Property(node => node.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(node => node.ArchitectureLayer).HasColumnName("architecture_layer");
        entity.Property(node => node.NodeKind).HasColumnName("node_kind");
        entity.Property(node => node.Environment).HasColumnName("environment");
        entity.Property(node => node.LifecycleStage).HasColumnName("lifecycle_stage");
        entity.Property(node => node.OrgUnitId).HasColumnName("org_unit_id");
        entity.Property(node => node.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        entity.Property(node => node.PublicDisplayName).HasColumnName("public_display_name").HasMaxLength(200);
        entity.Property(node => node.Description).HasColumnName("description");
        entity.Property(node => node.CriticalityTier).HasColumnName("criticality_tier");
        entity.Property(node => node.VisibilityTier).HasColumnName("visibility_tier").HasDefaultValue(VisibilityTier.Restricted);
        entity.Property(node => node.DataClassification).HasColumnName("data_classification");
        entity.Property(node => node.AuthMethod).HasColumnName("auth_method").HasMaxLength(60);
        entity.Property(node => node.HostingType).HasColumnName("hosting_type").HasMaxLength(200);
        entity.Property(node => node.ServiceUrl).HasColumnName("service_url").HasMaxLength(300);
        entity.Property(node => node.DocumentationUrl).HasColumnName("documentation_url").HasMaxLength(300);
        entity.Property(node => node.KnowledgebaseUrl).HasColumnName("knowledgebase_url").HasMaxLength(300);
        entity.Property(node => node.CodeRepoUrl).HasColumnName("code_repo_url").HasMaxLength(300);
        entity.Property(node => node.ComponentTypeId).HasColumnName("component_type_id");
        entity.Property(node => node.ManagementId).HasColumnName("management_id");
        entity.Property(node => node.SolutionTypeId).HasColumnName("solution_type_id");
        entity.Property(node => node.LifecycleOptionId).HasColumnName("lifecycle_option_id");
        entity.Property(node => node.FitId).HasColumnName("fit_id");
        entity.Property(node => node.EnvironmentName).HasColumnName("environment_name").HasMaxLength(50);
        entity.Property(node => node.TechnicalContact).HasColumnName("technical_contact").HasMaxLength(256);
        entity.HasOne<ComponentOption>().WithMany().HasForeignKey(node => node.ComponentTypeId);
        entity.HasOne<ComponentOption>().WithMany().HasForeignKey(node => node.ManagementId);
        entity.HasOne<ComponentOption>().WithMany().HasForeignKey(node => node.SolutionTypeId);
        entity.HasOne<ComponentOption>().WithMany().HasForeignKey(node => node.LifecycleOptionId);
        entity.HasOne<ComponentOption>().WithMany().HasForeignKey(node => node.FitId);
        entity.Property(node => node.CustomAttributes).HasColumnName("custom_attributes").HasColumnType("jsonb").IsRequired();
        entity.Property(node => node.LastVerifiedAt).HasColumnName("last_verified_at");
        entity.Property(node => node.NeedsApproval).HasColumnName("needs_approval").HasDefaultValue(false);
        entity.Property(node => node.CreatedAt).HasColumnName("created_at");
        entity.Property(node => node.UpdatedAt).HasColumnName("updated_at");
        entity.Property(node => node.RowVersion).HasColumnName("xmin").IsRowVersion();
        entity.HasOne<OrgUnit>().WithMany().HasForeignKey(node => node.OrgUnitId);
        entity.HasIndex(node => node.CustomAttributes).HasMethod("gin");
    }
}

internal sealed class ComponentOptionConfiguration : IEntityTypeConfiguration<ComponentOption>
{
    public void Configure(EntityTypeBuilder<ComponentOption> entity)
    {
        entity.ToTable("component_options", table =>
        {
            table.HasCheckConstraint("ck_component_options_group", "\"group\" IN ('kind', 'environment', 'component_type', 'management', 'solution_type', 'lifecycle', 'fit')");
            table.HasCheckConstraint("ck_component_options_name", "length(trim(name)) > 0");
            table.HasCheckConstraint("ck_component_options_behavior", "COALESCE((\"group\" = 'kind' AND behavior BETWEEN 1 AND 6) OR (\"group\" = 'environment' AND behavior BETWEEN 1 AND 4) OR (\"group\" = 'lifecycle' AND behavior BETWEEN 0 AND 3) OR (\"group\" IN ('component_type', 'management', 'solution_type', 'fit') AND behavior IS NULL), false)");
        });
        entity.HasKey(option => option.Id);
        entity.Property(option => option.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(option => option.Group).HasColumnName("group").HasMaxLength(30).IsRequired();
        entity.Property(option => option.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        entity.Property(option => option.Behavior).HasColumnName("behavior");
        entity.Property(option => option.SortOrder).HasColumnName("sort_order");
        entity.Property(option => option.IsActive).HasColumnName("is_active");
        entity.HasIndex(option => new { option.Group, option.Name }).IsUnique();
    }
}

internal sealed class OrgUnitConfiguration : IEntityTypeConfiguration<OrgUnit>
{
    public void Configure(EntityTypeBuilder<OrgUnit> entity)
    {
        entity.ToTable("org_units", table =>
        {
            table.HasCheckConstraint("ck_org_units_name", "length(trim(name)) > 0");
            table.HasCheckConstraint("ck_org_units_parent", "parent_org_unit_id IS NULL OR parent_org_unit_id <> id");
        });
        InventoryMapping.ConfigureSoftDelete(entity);
        entity.HasKey(unit => unit.Id);
        entity.Property(unit => unit.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(unit => unit.ParentOrgUnitId).HasColumnName("parent_org_unit_id");
        entity.Property(unit => unit.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        entity.HasOne<OrgUnit>().WithMany().HasForeignKey(unit => unit.ParentOrgUnitId);
    }
}

internal sealed class HostingTypeRuleConfiguration : IEntityTypeConfiguration<HostingTypeRule>
{
    public void Configure(EntityTypeBuilder<HostingTypeRule> entity)
    {
        entity.ToTable("hosting_type_rules");
        entity.HasKey(rule => new { rule.HostTypeId, rule.HostedTypeId });
        entity.Property(rule => rule.HostTypeId).HasColumnName("host_type_id");
        entity.Property(rule => rule.HostedTypeId).HasColumnName("hosted_type_id");
        entity.HasOne<ComponentOption>().WithMany().HasForeignKey(rule => rule.HostTypeId);
        entity.HasOne<ComponentOption>().WithMany().HasForeignKey(rule => rule.HostedTypeId);
    }
}

internal sealed class DependencyEdgeConfiguration : IEntityTypeConfiguration<DependencyEdge>
{
    public void Configure(EntityTypeBuilder<DependencyEdge> entity)
    {
            entity.ToTable("dependency_edges", table =>
            {
                table.HasCheckConstraint("ck_dependency_edges_nodes", "source_node_id <> target_node_id");
                table.HasCheckConstraint("ck_dependency_edges_severity", "edge_severity BETWEEN 1 AND 2");
                table.HasCheckConstraint("ck_dependency_edges_approval", "approval_status BETWEEN 0 AND 2");
                table.HasCheckConstraint("ck_dependency_edges_relationship", "relationship_type BETWEEN 1 AND 2");
                table.HasCheckConstraint("ck_dependency_edges_direction", "request_direction BETWEEN 0 AND 3");
                table.HasCheckConstraint("ck_dependency_edges_port", "network_port IS NULL OR network_port BETWEEN 1 AND 65535");
            });
            entity.HasKey(edge => edge.Id);
            entity.Property(edge => edge.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(edge => edge.SourceNodeId).HasColumnName("source_node_id");
            entity.Property(edge => edge.TargetNodeId).HasColumnName("target_node_id");
            entity.Property(edge => edge.Severity).HasColumnName("edge_severity");
            entity.Property(edge => edge.ApprovalStatus).HasColumnName("approval_status");
            entity.Property(edge => edge.Notes).HasColumnName("notes");
            entity.Property(edge => edge.CreatedByUserId).HasColumnName("created_by_user_id");
            entity.Property(edge => edge.CreatedAt).HasColumnName("created_at");
            entity.Property(edge => edge.RelationshipType).HasColumnName("relationship_type");
            entity.Property(edge => edge.RequestDirection).HasColumnName("request_direction");
            entity.Property(edge => edge.NetworkProtocol).HasColumnName("network_protocol").HasMaxLength(30);
            entity.Property(edge => edge.NetworkPort).HasColumnName("network_port");
            entity.Property(edge => edge.EncryptionRequirement).HasColumnName("encryption_requirement").HasMaxLength(80);
            entity.Property(edge => edge.EndedAt).HasColumnName("ended_at");
            entity.Property(edge => edge.EndedByUserId).HasColumnName("ended_by_user_id");
            entity.Property(edge => edge.RowVersion).HasColumnName("xmin").IsRowVersion();
            entity.HasOne<Node>().WithMany().HasForeignKey(edge => edge.SourceNodeId);
            entity.HasOne<Node>().WithMany().HasForeignKey(edge => edge.TargetNodeId);
            entity.HasOne<User>().WithMany().HasForeignKey(edge => edge.CreatedByUserId);
            entity.HasOne<User>().WithMany().HasForeignKey(edge => edge.EndedByUserId);
            entity.HasIndex(edge => edge.SourceNodeId).HasFilter("ended_at IS NULL");
            entity.HasIndex(edge => edge.TargetNodeId).HasFilter("ended_at IS NULL");
            entity.HasIndex(edge => new { edge.SourceNodeId, edge.TargetNodeId, edge.RelationshipType })
                .HasDatabaseName("IX_dependency_edges_active_endpoints").IsUnique().HasFilter("ended_at IS NULL");
    }
}

internal sealed class NodeStatusConfiguration : IEntityTypeConfiguration<NodeStatus>
{
    public void Configure(EntityTypeBuilder<NodeStatus> entity)
    {
            entity.ToTable("node_statuses", table =>
            {
                table.HasCheckConstraint("ck_node_statuses_status", "status BETWEEN 0 AND 2");
                table.HasCheckConstraint("ck_node_statuses_source_type", "length(trim(status_source)) > 0");
                table.HasCheckConstraint("ck_node_statuses_effective_source", "NOT is_effective OR status_source = 'Effective'");
            });
            entity.HasKey(status => status.Id);
            entity.Property(status => status.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(status => status.NodeId).HasColumnName("node_id");
            entity.Property(status => status.Status).HasColumnName("status");
            entity.Property(status => status.SourceType).HasColumnName("status_source").HasMaxLength(40).IsRequired();
            entity.Property(status => status.SourceId).HasColumnName("source_id");
            entity.Property(status => status.IsEffective).HasColumnName("is_effective");
            entity.Property(status => status.EffectiveFrom).HasColumnName("effective_from");
            entity.Property(status => status.EffectiveTo).HasColumnName("effective_to");
            entity.HasOne<Node>().WithMany().HasForeignKey(status => status.NodeId);
            entity.HasIndex(status => new { status.NodeId, status.EffectiveFrom });
            entity.HasIndex(status => status.NodeId).IsUnique()
                .HasFilter("is_effective AND effective_to IS NULL");
            entity.HasIndex(status => new { status.NodeId, status.SourceType, status.SourceId }).IsUnique()
                .HasFilter("NOT is_effective AND effective_to IS NULL");
    }
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> entity)
    {
        entity.ToTable("users", table => table.HasCheckConstraint("ck_users_display_name", "length(trim(display_name)) > 0"));
        InventoryMapping.ConfigureSoftDelete(entity);
        entity.HasKey(user => user.Id);
        entity.Property(user => user.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(user => user.DisplayName).HasColumnName("display_name").HasMaxLength(200).IsRequired();
        entity.Property(user => user.Email).HasColumnName("email").HasMaxLength(256);
        entity.Property(user => user.ExternalSubjectId).HasColumnName("external_subject_id").HasMaxLength(200);
        entity.Property(user => user.PartnerOutageAlerts).HasColumnName("partner_outage_alerts").HasDefaultValue(false);
        entity.HasIndex(user => user.ExternalSubjectId).IsUnique().HasFilter("deleted_at IS NULL AND external_subject_id IS NOT NULL");
    }
}

internal sealed class GroupConfiguration : IEntityTypeConfiguration<Group>
{
    public void Configure(EntityTypeBuilder<Group> entity)
    {
        entity.ToTable("groups", table => table.HasCheckConstraint("ck_groups_name", "length(trim(name)) > 0"));
        InventoryMapping.ConfigureSoftDelete(entity);
        entity.HasKey(group => group.Id);
        entity.Property(group => group.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(group => group.OrgUnitId).HasColumnName("org_unit_id");
        entity.Property(group => group.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        entity.Property(group => group.ExternalSourceKey).HasColumnName("external_source_key").HasMaxLength(200);
        entity.Property(group => group.CanCreateNodes).HasColumnName("can_create_nodes");
        entity.HasOne<OrgUnit>().WithMany().HasForeignKey(group => group.OrgUnitId);
        entity.HasIndex(group => group.ExternalSourceKey).IsUnique().HasFilter("deleted_at IS NULL AND external_source_key IS NOT NULL");
    }
}

internal sealed class GroupMemberConfiguration : IEntityTypeConfiguration<GroupMember>
{
    public void Configure(EntityTypeBuilder<GroupMember> entity)
    {
        entity.ToTable("group_members");
        entity.HasKey(member => new { member.GroupId, member.UserId });
        entity.Property(member => member.GroupId).HasColumnName("group_id");
        entity.Property(member => member.UserId).HasColumnName("user_id");
        entity.HasOne<Group>().WithMany().HasForeignKey(member => member.GroupId);
        entity.HasOne<User>().WithMany().HasForeignKey(member => member.UserId);
    }
}

internal sealed class NodeOwnerConfiguration : IEntityTypeConfiguration<NodeOwner>
{
    public void Configure(EntityTypeBuilder<NodeOwner> entity)
    {
        entity.ToTable("node_owners", table => table.HasCheckConstraint("ck_node_owners_type", "owner_type BETWEEN 1 AND 2"));
        entity.HasKey(owner => new { owner.NodeId, owner.UserId, owner.OwnerType });
        entity.Property(owner => owner.NodeId).HasColumnName("node_id");
        entity.Property(owner => owner.UserId).HasColumnName("user_id");
        entity.Property(owner => owner.OwnerType).HasColumnName("owner_type");
        entity.HasOne<Node>().WithMany().HasForeignKey(owner => owner.NodeId);
        entity.HasOne<User>().WithMany().HasForeignKey(owner => owner.UserId);
    }
}

internal sealed class NodeGroupPermissionConfiguration : IEntityTypeConfiguration<NodeGroupPermission>
{
    public void Configure(EntityTypeBuilder<NodeGroupPermission> entity)
    {
        entity.ToTable("node_group_permissions", table => table.HasCheckConstraint("ck_node_group_permissions_access", "access_level BETWEEN 1 AND 4"));
        entity.HasKey(permission => new { permission.NodeId, permission.GroupId });
        entity.Property(permission => permission.NodeId).HasColumnName("node_id");
        entity.Property(permission => permission.GroupId).HasColumnName("group_id");
        entity.Property(permission => permission.AccessLevel).HasColumnName("access_level");
        entity.HasOne<Node>().WithMany().HasForeignKey(permission => permission.NodeId);
        entity.HasOne<Group>().WithMany().HasForeignKey(permission => permission.GroupId);
    }

    internal sealed class InventoryAuditRecordConfiguration : IEntityTypeConfiguration<InventoryAuditRecord>
    {
        public void Configure(EntityTypeBuilder<InventoryAuditRecord> entity)
        {
            entity.ToTable("inventory_audit_records");
            entity.HasKey(record => record.Id);
            entity.Property(record => record.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(record => record.ActorUserId).HasColumnName("actor_user_id");
            entity.Property(record => record.ActorRole).HasColumnName("actor_role").HasMaxLength(80);
            entity.Property(record => record.TargetId).HasColumnName("target_id");
            entity.Property(record => record.RelatedId).HasColumnName("related_id");
            entity.Property(record => record.Action).HasColumnName("action").HasMaxLength(80).IsRequired();
            entity.Property(record => record.CreatedAt).HasColumnName("created_at");
            entity.HasOne<User>().WithMany().HasForeignKey(record => record.ActorUserId);
            entity.HasIndex(record => new { record.TargetId, record.CreatedAt });
        }

        internal sealed class VendorConfiguration : IEntityTypeConfiguration<Vendor>
        {
            public void Configure(EntityTypeBuilder<Vendor> entity)
            {
                entity.ToTable("vendors", table => table.HasCheckConstraint("ck_vendors_name", "length(trim(name)) > 0"));
                InventoryMapping.ConfigureSoftDelete(entity);
                entity.HasKey(vendor => vendor.Id);
                entity.Property(vendor => vendor.Id).HasColumnName("id").ValueGeneratedNever();
                entity.Property(vendor => vendor.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
                entity.Property(vendor => vendor.ContactName).HasColumnName("contact_name").HasMaxLength(150);
                entity.Property(vendor => vendor.ContactEmail).HasColumnName("contact_email").HasMaxLength(256);
                entity.Property(vendor => vendor.Notes).HasColumnName("notes");
                entity.Property(vendor => vendor.RowVersion).HasColumnName("xmin").IsRowVersion();
                entity.HasIndex(vendor => vendor.Name).IsUnique().HasFilter("deleted_at IS NULL");
            }
        }

        internal sealed class ApplicationProfileConfiguration : IEntityTypeConfiguration<ApplicationProfile>
        {
            public void Configure(EntityTypeBuilder<ApplicationProfile> entity)
            {
                entity.ToTable("application_profiles");
                entity.HasKey(profile => profile.NodeId);
                entity.Property(profile => profile.NodeId).HasColumnName("node_id").ValueGeneratedNever();
                entity.Property(profile => profile.VendorId).HasColumnName("vendor_id");
                entity.Property(profile => profile.HasSupportContract).HasColumnName("has_support_contract");
                entity.Property(profile => profile.DeploymentMethod).HasColumnName("deployment_method");
                entity.Property(profile => profile.TargetState).HasColumnName("target_state");
                entity.Property(profile => profile.AssessmentScore).HasColumnName("assessment_score").HasPrecision(5, 2);
                entity.Property(profile => profile.TechnicalFit).HasColumnName("technical_fit");
                entity.Property(profile => profile.StandardsStatus).HasColumnName("standards_status");
                entity.Property(profile => profile.IsCentrallyManaged).HasColumnName("is_centrally_managed");
                entity.Property(profile => profile.WafEnabled).HasColumnName("waf_enabled");
                entity.Property(profile => profile.InternetFacing).HasColumnName("internet_facing");
                entity.Property(profile => profile.DataResidency).HasColumnName("data_residency");
                entity.Property(profile => profile.Rto).HasColumnName("rto");
                entity.Property(profile => profile.Rpo).HasColumnName("rpo");
                entity.Property(profile => profile.TicketCategoryQueue).HasColumnName("ticket_category_queue");
                entity.Property(profile => profile.SupportTier).HasColumnName("support_tier");
                entity.Property(profile => profile.Aliases).HasColumnName("aliases");
                entity.HasOne<Node>().WithOne().HasForeignKey<ApplicationProfile>(profile => profile.NodeId);
                entity.HasOne<Vendor>().WithMany().HasForeignKey(profile => profile.VendorId);
            }
        }

        internal sealed class IntegrationProfileConfiguration : IEntityTypeConfiguration<IntegrationProfile>
        {
            public void Configure(EntityTypeBuilder<IntegrationProfile> entity)
            {
                entity.ToTable("integration_profiles");
                entity.HasKey(profile => profile.NodeId);
                entity.Property(profile => profile.NodeId).HasColumnName("node_id").ValueGeneratedNever();
                entity.Property(profile => profile.InterfaceType).HasColumnName("interface_type");
                entity.Property(profile => profile.Direction).HasColumnName("direction");
                entity.Property(profile => profile.Frequency).HasColumnName("frequency");
                entity.Property(profile => profile.Volume).HasColumnName("volume");
                entity.Property(profile => profile.DataFormat).HasColumnName("data_format");
                entity.Property(profile => profile.AssessmentScore).HasColumnName("assessment_score").HasPrecision(5, 2);
                entity.Property(profile => profile.SlaWindow).HasColumnName("sla_window");
                entity.HasOne<Node>().WithOne().HasForeignKey<IntegrationProfile>(profile => profile.NodeId);
            }
        }

        internal sealed class ComponentProfileConfiguration : IEntityTypeConfiguration<ComponentProfile>
        {
            public void Configure(EntityTypeBuilder<ComponentProfile> entity)
            {
                entity.ToTable("component_profiles", table => table.HasCheckConstraint(
                    "ck_component_profiles_technology_sublayer",
                    "technology_sublayer IS NULL OR technology_sublayer BETWEEN 1 AND 2"));
                entity.HasKey(profile => profile.NodeId);
                entity.Property(profile => profile.NodeId).HasColumnName("node_id").ValueGeneratedNever();
                entity.Property(profile => profile.TechnologySublayer).HasColumnName("technology_sublayer");
                entity.Property(profile => profile.HostnameOrFqdn).HasColumnName("hostname_or_fqdn");
                entity.Property(profile => profile.IpOrSubnet).HasColumnName("ip_or_subnet");
                entity.Property(profile => profile.OsPlatform).HasColumnName("os_platform");
                entity.Property(profile => profile.HostingLocation).HasColumnName("hosting_location");
                entity.Property(profile => profile.PatchWindow).HasColumnName("patch_window");
                entity.Property(profile => profile.MonitoringUrl).HasColumnName("monitoring_url");
                entity.HasOne<Node>().WithOne().HasForeignKey<ComponentProfile>(profile => profile.NodeId);
            }

            internal sealed class TaxonomyPresetConfiguration : IEntityTypeConfiguration<TaxonomyPreset>
            {
                public void Configure(EntityTypeBuilder<TaxonomyPreset> entity)
                {
                    entity.ToTable("taxonomy_presets");
                    entity.HasKey(p => p.Id);
                    entity.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
                    entity.Property(p => p.Code).HasColumnName("code").HasMaxLength(50).IsRequired();
                    entity.Property(p => p.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
                    entity.Property(p => p.Version).HasColumnName("version").HasMaxLength(30).IsRequired();
                    entity.Property(p => p.IsBuiltIn).HasColumnName("is_built_in");
                    entity.Property(p => p.IsActive).HasColumnName("is_active");
                    entity.Property(p => p.CreatedAt).HasColumnName("created_at");
                    entity.HasIndex(p => p.Code).IsUnique();
                    entity.HasIndex(p => p.IsActive).IsUnique().HasFilter("is_active");
                }
            }

            internal sealed class LookupOptionConfiguration : IEntityTypeConfiguration<LookupOption>
            {
                public void Configure(EntityTypeBuilder<LookupOption> entity)
                {
                    entity.ToTable("lookup_options", table => table.HasCheckConstraint("ck_lookup_options_group", "option_group BETWEEN 1 AND 3"));
                    entity.HasKey(o => o.Id);
                    entity.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
                    entity.Property(o => o.TaxonomyPresetId).HasColumnName("taxonomy_preset_id");
                    entity.Property(o => o.OptionGroup).HasColumnName("option_group");
                    entity.Property(o => o.Code).HasColumnName("code").HasMaxLength(60).IsRequired();
                    entity.Property(o => o.Domain).HasColumnName("domain").HasMaxLength(100);
                    entity.Property(o => o.DisplayName).HasColumnName("display_name").HasMaxLength(200).IsRequired();
                    entity.Property(o => o.Description).HasColumnName("description");
                    entity.Property(o => o.SortOrder).HasColumnName("sort_order");
                    entity.Property(o => o.IsActive).HasColumnName("is_active");
                    entity.HasIndex(o => new { o.TaxonomyPresetId, o.OptionGroup, o.Code }).IsUnique();
                    entity.HasOne<TaxonomyPreset>().WithMany().HasForeignKey(o => o.TaxonomyPresetId);
                }
            }

            internal sealed class NodeFrameworkTagConfiguration : IEntityTypeConfiguration<NodeFrameworkTag>
            {
                public void Configure(EntityTypeBuilder<NodeFrameworkTag> entity)
                {
                    entity.ToTable("node_framework_tags");
                    entity.HasKey(tag => new { tag.NodeId, tag.LookupOptionId });
                    entity.Property(tag => tag.NodeId).HasColumnName("node_id");
                    entity.Property(tag => tag.LookupOptionId).HasColumnName("lookup_option_id");
                    entity.HasOne<Node>().WithMany().HasForeignKey(tag => tag.NodeId);
                    entity.HasOne<LookupOption>().WithMany().HasForeignKey(tag => tag.LookupOptionId);
                }

                internal sealed class UiLabelOverrideConfiguration : IEntityTypeConfiguration<UiLabelOverride>
                {
                    public void Configure(EntityTypeBuilder<UiLabelOverride> entity)
                    {
                        entity.ToTable("ui_label_overrides");
                        entity.HasKey(label => label.Id);
                        entity.Property(label => label.Id).HasColumnName("id").ValueGeneratedNever();
                        entity.Property(label => label.TaxonomyPresetId).HasColumnName("taxonomy_preset_id");
                        entity.Property(label => label.EntityKey).HasColumnName("entity_key").HasMaxLength(60).IsRequired();
                        entity.Property(label => label.SingularLabel).HasColumnName("singular_label").HasMaxLength(100).IsRequired();
                        entity.Property(label => label.PluralLabel).HasColumnName("plural_label").HasMaxLength(100).IsRequired();
                        entity.HasIndex(label => new { label.TaxonomyPresetId, label.EntityKey }).IsUnique();
                        entity.HasOne<TaxonomyPreset>().WithMany().HasForeignKey(label => label.TaxonomyPresetId);
                    }
                }

                internal sealed class CustomFieldDefinitionConfiguration : IEntityTypeConfiguration<CustomFieldDefinition>
                {
                    public void Configure(EntityTypeBuilder<CustomFieldDefinition> entity)
                    {
                        entity.ToTable("custom_field_definitions", table =>
                        {
                            table.HasCheckConstraint("ck_custom_fields_type", "data_type BETWEEN 1 AND 5");
                            table.HasCheckConstraint("ck_custom_fields_kind", "target_node_kind BETWEEN 1 AND 6");
                            table.HasCheckConstraint("ck_custom_fields_options", "options_json IS NULL OR jsonb_typeof(options_json) = 'array'");
                        });
                        InventoryMapping.ConfigureSoftDelete(entity);
                        entity.HasKey(field => field.Id);
                        entity.Property(field => field.Id).HasColumnName("id").ValueGeneratedNever();
                        entity.Property(field => field.TargetNodeKind).HasColumnName("target_node_kind");
                        entity.Property(field => field.Key).HasColumnName("key").HasMaxLength(60).IsRequired();
                        entity.Property(field => field.Label).HasColumnName("label").HasMaxLength(120).IsRequired();
                        entity.Property(field => field.DataType).HasColumnName("data_type");
                        entity.Property(field => field.OptionsJson).HasColumnName("options_json").HasColumnType("jsonb");
                        entity.Property(field => field.SectionGroup).HasColumnName("section_group").HasMaxLength(60);
                        entity.Property(field => field.IsRequired).HasColumnName("is_required");
                        entity.Property(field => field.IsActive).HasColumnName("is_active");
                        entity.HasIndex(field => new { field.TargetNodeKind, field.Key }).IsUnique().HasFilter("deleted_at IS NULL");
                    }
                }
            }
        }
    }
}
