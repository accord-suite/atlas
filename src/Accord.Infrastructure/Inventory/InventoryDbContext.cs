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
    public DbSet<OrgUnit> OrgUnits => Set<OrgUnit>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();
    public DbSet<NodeOwner> NodeOwners => Set<NodeOwner>();
    public DbSet<NodeGroupPermission> NodeGroupPermissions => Set<NodeGroupPermission>();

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
        entity.Property(node => node.CustomAttributes).HasColumnName("custom_attributes").HasColumnType("jsonb").IsRequired();
        entity.Property(node => node.LastVerifiedAt).HasColumnName("last_verified_at");
        entity.Property(node => node.CreatedAt).HasColumnName("created_at");
        entity.Property(node => node.UpdatedAt).HasColumnName("updated_at");
        entity.Property(node => node.RowVersion).HasColumnName("xmin").IsRowVersion();
        entity.HasOne<OrgUnit>().WithMany().HasForeignKey(node => node.OrgUnitId);
        entity.HasIndex(node => node.CustomAttributes).HasMethod("gin");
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
}
