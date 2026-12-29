using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Accord.Infrastructure;

public sealed class DemoDbContext(DbContextOptions<DemoDbContext> options) : DbContext(options)
{
    public DbSet<DemoNode> Nodes => Set<DemoNode>();
    public DbSet<DemoDependency> Dependencies => Set<DemoDependency>();
    public DbSet<DemoSettings> Settings => Set<DemoSettings>();
    public DbSet<DemoOutage> Outages => Set<DemoOutage>();
    public DbSet<DemoNodeGroupPermission> NodeGroupPermissions => Set<DemoNodeGroupPermission>();
    public DbSet<DemoIncidentUpdate> IncidentUpdates => Set<DemoIncidentUpdate>();
    public DbSet<DemoSchemaVersion> SchemaVersions => Set<DemoSchemaVersion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DemoNode>(entity =>
        {
            entity.ToTable("demo_nodes", table => table.HasCheckConstraint("ck_demo_nodes_layer", "layer BETWEEN 1 AND 3"));
            entity.HasKey(node => node.Id);
            entity.Property(node => node.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(node => node.Name).HasColumnName("name").HasMaxLength(200);
            entity.Property(node => node.Kind).HasColumnName("kind").HasMaxLength(40);
            entity.Property(node => node.Layer).HasColumnName("layer");
            entity.Property(node => node.IsDatabase).HasColumnName("is_database");
            entity.HasIndex(node => node.IsDatabase).HasDatabaseName("demo_nodes_database_idx")
                .IsUnique().HasFilter("is_database");
        });
        modelBuilder.Entity<DemoDependency>(entity =>
        {
            entity.ToTable("demo_dependencies", table =>
            {
                table.HasCheckConstraint("ck_demo_dependencies_severity", "severity IN ('Hard', 'Soft')");
                table.HasCheckConstraint("ck_demo_dependencies_self", "source_id <> target_id");
            });
            entity.HasKey(edge => new { edge.SourceId, edge.TargetId });
            entity.Property(edge => edge.SourceId).HasColumnName("source_id");
            entity.Property(edge => edge.TargetId).HasColumnName("target_id");
            entity.Property(edge => edge.Severity).HasColumnName("severity").HasMaxLength(4);
            entity.HasOne<DemoNode>().WithMany().HasForeignKey(edge => edge.SourceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DemoNode>().WithMany().HasForeignKey(edge => edge.TargetId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DemoSettings>(entity =>
        {
            entity.ToTable("demo_settings", table => table.HasCheckConstraint("ck_demo_settings_id", "id = 1"));
            entity.HasKey(settings => settings.Id);
            entity.Property(settings => settings.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(settings => settings.OutageActive).HasColumnName("outage_active");
        });
        modelBuilder.Entity<DemoOutage>(entity =>
        {
            entity.ToTable("demo_outages", table =>
            {
                table.HasCheckConstraint("ck_demo_outages_title", "length(trim(title)) > 0");
                table.HasCheckConstraint("ck_demo_outages_severity", "severity IN ('Degraded', 'Outage')");
                table.HasCheckConstraint("ck_demo_outages_resolution", "(resolved_at IS NULL) = (resolved_by IS NULL)");
            });
            entity.HasKey(outage => outage.Id);
            entity.Property(outage => outage.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(outage => outage.NodeId).HasColumnName("node_id");
            entity.Property(outage => outage.Title).HasColumnName("title").HasMaxLength(160);
            entity.Property(outage => outage.Severity).HasColumnName("severity").HasMaxLength(8);
            entity.Property(outage => outage.CreatedAt).HasColumnName("created_at");
            entity.Property(outage => outage.CreatedBy).HasColumnName("created_by").HasMaxLength(40);
            entity.Property(outage => outage.ResolvedAt).HasColumnName("resolved_at");
            entity.Property(outage => outage.ResolvedBy).HasColumnName("resolved_by").HasMaxLength(40);
            entity.HasOne<DemoNode>().WithMany().HasForeignKey(outage => outage.NodeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(outage => outage.NodeId).HasDatabaseName("demo_outages_active_idx")
                .HasFilter("resolved_at IS NULL");
        });
        modelBuilder.Entity<DemoNodeGroupPermission>(entity =>
        {
            entity.ToTable("demo_node_group_permissions", table =>
            {
                table.HasCheckConstraint("ck_demo_group_key", "group_key = 'partners'");
                table.HasCheckConstraint("ck_demo_group_access", "access_level BETWEEN 1 AND 4");
            });
            entity.HasKey(permission => new { permission.NodeId, permission.GroupKey });
            entity.Property(permission => permission.NodeId).HasColumnName("node_id");
            entity.Property(permission => permission.GroupKey).HasColumnName("group_key").HasMaxLength(40);
            entity.Property(permission => permission.AccessLevel).HasColumnName("access_level");
            entity.HasOne<DemoNode>().WithMany().HasForeignKey(permission => permission.NodeId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DemoIncidentUpdate>(entity =>
        {
            entity.ToTable("demo_incident_updates", table =>
                table.HasCheckConstraint("ck_demo_incident_update_message", "length(trim(message)) > 0"));
            entity.HasKey(update => update.Id);
            entity.Property(update => update.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(update => update.IncidentId).HasColumnName("incident_id");
            entity.Property(update => update.Message).HasColumnName("message").HasMaxLength(2000);
            entity.Property(update => update.CreatedAt).HasColumnName("created_at");
            entity.Property(update => update.CreatedBy).HasColumnName("created_by").HasMaxLength(40);
            entity.HasOne<DemoOutage>().WithMany().HasForeignKey(update => update.IncidentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(update => new { update.IncidentId, update.CreatedAt, update.Id })
                .HasDatabaseName("demo_incident_updates_timeline_idx");
        });
        modelBuilder.Entity<DemoSchemaVersion>(entity =>
        {
            entity.ToTable("demo_schema_version", table =>
            {
                table.HasCheckConstraint("ck_demo_schema_version_id", "id = 1");
                table.HasCheckConstraint("ck_demo_schema_version_positive", "version > 0");
            });
            entity.HasKey(version => version.Id);
            entity.Property(version => version.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(version => version.Version).HasColumnName("version");
        });
    }
}

public sealed class DemoDbContextFactory : IDesignTimeDbContextFactory<DemoDbContext>
{
    public DemoDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<DemoDbContext>()
            .UseNpgsql("Host=localhost;Database=accord_design;Username=accord_design",
                options => options.MigrationsHistoryTable("__EFDemoMigrationsHistory"))
            .Options);
}

public sealed class DemoSchemaVersion
{
    public int Id { get; set; }
    public int Version { get; set; }
}

public sealed class DemoNode
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public int Layer { get; set; }
    public bool IsDatabase { get; set; }
}

public sealed class DemoDependency
{
    public Guid SourceId { get; set; }
    public Guid TargetId { get; set; }
    public string Severity { get; set; } = "";
}

public sealed class DemoSettings
{
    public int Id { get; set; }
    public bool OutageActive { get; set; }
}

public sealed class DemoOutage
{
    public Guid Id { get; set; }
    public Guid NodeId { get; set; }
    public string Title { get; set; } = "";
    public string Severity { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? ResolvedBy { get; set; }
}

public sealed class DemoNodeGroupPermission
{
    public Guid NodeId { get; set; }
    public string GroupKey { get; set; } = "";
    public short AccessLevel { get; set; }
}

public sealed class DemoIncidentUpdate
{
    public Guid Id { get; set; }
    public Guid IncidentId { get; set; }
    public string Message { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";
}
