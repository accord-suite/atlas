using Accord.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Accord.Infrastructure.Inventory;

internal sealed class OutageConfiguration : IEntityTypeConfiguration<Outage>
{
    public void Configure(EntityTypeBuilder<Outage> entity)
    {
        entity.ToTable("outages", table =>
        {
            table.HasCheckConstraint("ck_outages_title", "length(trim(title)) > 0");
            table.HasCheckConstraint("ck_outages_type", "outage_type BETWEEN 1 AND 2");
            table.HasCheckConstraint("ck_outages_severity", "severity BETWEEN 1 AND 3");
            table.HasCheckConstraint("ck_outages_frequency", "frequency BETWEEN 1 AND 3");
            table.HasCheckConstraint("ck_outages_window", "ends_at IS NULL OR ends_at > starts_at");
        });
        InventoryMapping.ConfigureSoftDelete(entity);
        entity.HasKey(outage => outage.Id);
        entity.Property(outage => outage.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(outage => outage.Title).HasColumnName("title").HasMaxLength(160).IsRequired();
        entity.Property(outage => outage.Description).HasColumnName("description").HasMaxLength(4000);
        entity.Property(outage => outage.Type).HasColumnName("outage_type");
        entity.Property(outage => outage.Severity).HasColumnName("severity");
        entity.Property(outage => outage.Frequency).HasColumnName("frequency");
        entity.Property(outage => outage.StartsAt).HasColumnName("starts_at");
        entity.Property(outage => outage.EndsAt).HasColumnName("ends_at");
        entity.Property(outage => outage.ActivatedAt).HasColumnName("activated_at");
        entity.Property(outage => outage.CreatedByUserId).HasColumnName("created_by_user_id");
        entity.Property(outage => outage.CreatedAt).HasColumnName("created_at");
        entity.Property(outage => outage.ResolvedAt).HasColumnName("resolved_at");
        entity.Property(outage => outage.ResolvedByUserId).HasColumnName("resolved_by_user_id");
        entity.Property(outage => outage.RowVersion).HasColumnName("xmin").IsRowVersion();
        entity.HasOne<Accord.Domain.Organization.User>().WithMany().HasForeignKey(outage => outage.CreatedByUserId);
        entity.HasOne<Accord.Domain.Organization.User>().WithMany().HasForeignKey(outage => outage.ResolvedByUserId);
        entity.HasIndex(outage => outage.StartsAt);
        entity.HasIndex(outage => outage.ResolvedAt);
    }
}

internal sealed class OutageComponentConfiguration : IEntityTypeConfiguration<OutageComponent>
{
    public void Configure(EntityTypeBuilder<OutageComponent> entity)
    {
        entity.ToTable("outage_components");
        entity.HasKey(component => new { component.OutageId, component.NodeId });
        entity.Property(component => component.OutageId).HasColumnName("outage_id");
        entity.Property(component => component.NodeId).HasColumnName("node_id");
        entity.HasOne<Outage>().WithMany().HasForeignKey(component => component.OutageId);
        entity.HasOne<Node>().WithMany().HasForeignKey(component => component.NodeId);
        entity.HasIndex(component => component.NodeId);
    }
}

internal sealed class OutageUpdateConfiguration : IEntityTypeConfiguration<OutageUpdate>
{
    public void Configure(EntityTypeBuilder<OutageUpdate> entity)
    {
        entity.ToTable("outage_updates", table =>
            table.HasCheckConstraint("ck_outage_updates_message", "length(trim(message)) > 0"));
        entity.HasKey(update => update.Id);
        entity.Property(update => update.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(update => update.OutageId).HasColumnName("outage_id");
        entity.Property(update => update.Message).HasColumnName("message").HasMaxLength(2000).IsRequired();
        entity.Property(update => update.CreatedByUserId).HasColumnName("created_by_user_id");
        entity.Property(update => update.CreatedAt).HasColumnName("created_at");
        entity.HasOne<Outage>().WithMany().HasForeignKey(update => update.OutageId);
        entity.HasOne<Accord.Domain.Organization.User>().WithMany().HasForeignKey(update => update.CreatedByUserId);
        entity.HasIndex(update => new { update.OutageId, update.CreatedAt });
    }
}

internal sealed class OutageImpactSnapshotConfiguration : IEntityTypeConfiguration<OutageImpactSnapshot>
{
    public void Configure(EntityTypeBuilder<OutageImpactSnapshot> entity)
    {
        entity.ToTable("outage_impact_snapshots", table =>
        {
            table.HasCheckConstraint("ck_outage_impact_snapshots_status", "status BETWEEN 0 AND 2");
            table.HasCheckConstraint("ck_outage_impact_snapshots_hop", "hop_distance >= 0");
        });
        entity.HasKey(snapshot => snapshot.Id);
        entity.Property(snapshot => snapshot.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(snapshot => snapshot.OutageId).HasColumnName("outage_id");
        entity.Property(snapshot => snapshot.RootNodeId).HasColumnName("root_node_id");
        entity.Property(snapshot => snapshot.ImpactedNodeId).HasColumnName("impacted_node_id");
        entity.Property(snapshot => snapshot.Status).HasColumnName("status");
        entity.Property(snapshot => snapshot.HopDistance).HasColumnName("hop_distance");
        entity.Property(snapshot => snapshot.IsNotActuallyAffected).HasColumnName("is_not_actually_affected");
        entity.Property(snapshot => snapshot.CorrectedAt).HasColumnName("corrected_at");
        entity.Property(snapshot => snapshot.CorrectedByUserId).HasColumnName("corrected_by_user_id");
        entity.HasOne<Outage>().WithMany().HasForeignKey(snapshot => snapshot.OutageId);
        entity.HasOne<Node>().WithMany().HasForeignKey(snapshot => snapshot.RootNodeId);
        entity.HasOne<Node>().WithMany().HasForeignKey(snapshot => snapshot.ImpactedNodeId);
        entity.HasOne<Accord.Domain.Organization.User>().WithMany().HasForeignKey(snapshot => snapshot.CorrectedByUserId);
        entity.HasIndex(snapshot => new { snapshot.OutageId, snapshot.RootNodeId, snapshot.ImpactedNodeId }).IsUnique();
        entity.HasIndex(snapshot => new { snapshot.OutageId, snapshot.ImpactedNodeId });
    }
}

internal sealed class OutageHealthCheckRequestConfiguration : IEntityTypeConfiguration<OutageHealthCheckRequest>
{
    public void Configure(EntityTypeBuilder<OutageHealthCheckRequest> entity)
    {
        entity.ToTable("outage_health_check_requests");
        entity.HasKey(request => request.Id);
        entity.Property(request => request.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(request => request.OutageId).HasColumnName("outage_id");
        entity.Property(request => request.NodeId).HasColumnName("node_id");
        entity.Property(request => request.RequestedByUserId).HasColumnName("requested_by_user_id");
        entity.Property(request => request.RequestedAt).HasColumnName("requested_at");
        entity.HasOne<Outage>().WithMany().HasForeignKey(request => request.OutageId);
        entity.HasOne<Node>().WithMany().HasForeignKey(request => request.NodeId);
        entity.HasOne<Accord.Domain.Organization.User>().WithMany().HasForeignKey(request => request.RequestedByUserId);
        entity.HasIndex(request => new { request.OutageId, request.NodeId }).IsUnique();
    }
}

internal sealed class OutageHealthCheckResponseConfiguration : IEntityTypeConfiguration<OutageHealthCheckResponse>
{
    public void Configure(EntityTypeBuilder<OutageHealthCheckResponse> entity)
    {
        entity.ToTable("outage_health_check_responses", table =>
        {
            table.HasCheckConstraint("ck_outage_health_check_responses_result", "result BETWEEN 1 AND 2");
            table.HasCheckConstraint("ck_outage_health_check_responses_comments", "comments IS NULL OR length(comments) <= 2000");
        });
        entity.HasKey(response => response.Id);
        entity.Property(response => response.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(response => response.RequestId).HasColumnName("request_id");
        entity.Property(response => response.RespondedByUserId).HasColumnName("responded_by_user_id");
        entity.Property(response => response.Result).HasColumnName("result");
        entity.Property(response => response.Comments).HasColumnName("comments").HasMaxLength(2000);
        entity.Property(response => response.RespondedAt).HasColumnName("responded_at");
        entity.Property(response => response.RowVersion).HasColumnName("xmin").IsRowVersion();
        entity.HasOne<OutageHealthCheckRequest>().WithMany().HasForeignKey(response => response.RequestId);
        entity.HasOne<Accord.Domain.Organization.User>().WithMany().HasForeignKey(response => response.RespondedByUserId);
        entity.HasIndex(response => new { response.RequestId, response.RespondedByUserId }).IsUnique();
    }
}

internal sealed class DispatchControlRecordConfiguration : IEntityTypeConfiguration<DispatchControlRecord>
{
    public void Configure(EntityTypeBuilder<DispatchControlRecord> entity)
    {
        entity.ToTable("dispatch_control_records", table =>
        {
            table.HasCheckConstraint("ck_dispatch_control_records_event_type", "length(trim(event_type)) > 0");
            table.HasCheckConstraint("ck_dispatch_control_records_status", "processing_status BETWEEN 0 AND 3");
            table.HasCheckConstraint("ck_dispatch_control_records_attempts", "attempt_count >= 0");
            table.HasCheckConstraint("ck_dispatch_control_records_error", "last_error IS NULL OR length(last_error) <= 2000");
        });
        entity.HasKey(record => record.Id);
        entity.Property(record => record.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(record => record.EventType).HasColumnName("event_type").HasMaxLength(100).IsRequired();
        entity.Property(record => record.AggregateId).HasColumnName("aggregate_id");
        entity.Property(record => record.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
        entity.Property(record => record.DeduplicationKey).HasColumnName("deduplication_key").HasMaxLength(100);
        entity.Property(record => record.CreatedAt).HasColumnName("created_at");
        entity.Property(record => record.ProcessingStatus).HasColumnName("processing_status")
            .HasDefaultValue(DispatchProcessingStatus.Pending);
        entity.Property(record => record.AttemptCount).HasColumnName("attempt_count").HasDefaultValue(0);
        entity.Property(record => record.NextAttemptAt).HasColumnName("next_attempt_at");
        entity.Property(record => record.ProcessingStartedAt).HasColumnName("processing_started_at");
        entity.Property(record => record.CompletedAt).HasColumnName("completed_at");
        entity.Property(record => record.LastError).HasColumnName("last_error").HasMaxLength(2000);
        entity.HasIndex(record => new { record.CreatedAt, record.Id });
        entity.HasIndex(record => new { record.ProcessingStatus, record.NextAttemptAt, record.CreatedAt })
            .HasFilter("processing_status IN (0, 1)");
        entity.HasIndex(record => record.DeduplicationKey).IsUnique()
            .HasFilter("processing_status = 0 AND deduplication_key IS NOT NULL");
    }
}

internal sealed class NodeNotificationSubscriptionConfiguration : IEntityTypeConfiguration<NodeNotificationSubscription>
{
    public void Configure(EntityTypeBuilder<NodeNotificationSubscription> entity)
    {
        entity.ToTable("node_notification_subscriptions");
        entity.HasKey(subscription => new { subscription.NodeId, subscription.UserId });
        entity.Property(subscription => subscription.NodeId).HasColumnName("node_id");
        entity.Property(subscription => subscription.UserId).HasColumnName("user_id");
        entity.Property(subscription => subscription.OutageEmailEnabled).HasColumnName("outage_email_enabled");
        entity.Property(subscription => subscription.HealthCheckEmailEnabled).HasColumnName("health_check_email_enabled");
        entity.HasOne<Node>().WithMany().HasForeignKey(subscription => subscription.NodeId);
        entity.HasOne<Accord.Domain.Organization.User>().WithMany().HasForeignKey(subscription => subscription.UserId);
        entity.HasIndex(subscription => subscription.UserId);
    }
}

internal sealed class OutageMuteConfiguration : IEntityTypeConfiguration<OutageMute>
{
    public void Configure(EntityTypeBuilder<OutageMute> entity)
    {
        entity.ToTable("outage_mutes");
        entity.HasKey(mute => new { mute.OutageId, mute.UserId });
        entity.Property(mute => mute.OutageId).HasColumnName("outage_id");
        entity.Property(mute => mute.UserId).HasColumnName("user_id");
        entity.Property(mute => mute.MutedUntil).HasColumnName("muted_until");
        entity.Property(mute => mute.CreatedAt).HasColumnName("created_at");
        entity.HasOne<Outage>().WithMany().HasForeignKey(mute => mute.OutageId);
        entity.HasOne<Accord.Domain.Organization.User>().WithMany().HasForeignKey(mute => mute.UserId);
        entity.HasIndex(mute => mute.UserId);
    }
}

internal sealed class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> entity)
    {
        entity.ToTable("notification_logs", table =>
        {
            table.HasCheckConstraint("ck_notification_logs_channel", "channel BETWEEN 1 AND 2");
            table.HasCheckConstraint("ck_notification_logs_status", "status BETWEEN 0 AND 3");
            table.HasCheckConstraint("ck_notification_logs_attempts", "attempt_count >= 0");
            table.HasCheckConstraint("ck_notification_logs_error", "last_error IS NULL OR length(last_error) <= 2000");
        });
        entity.HasKey(log => log.Id);
        entity.Property(log => log.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(log => log.DispatchControlRecordId).HasColumnName("dispatch_control_record_id");
        entity.Property(log => log.RecipientUserId).HasColumnName("recipient_user_id");
        entity.Property(log => log.Channel).HasColumnName("channel");
        entity.Property(log => log.Status).HasColumnName("status");
        entity.Property(log => log.AttemptCount).HasColumnName("attempt_count");
        entity.Property(log => log.LastError).HasColumnName("last_error").HasMaxLength(2000);
        entity.Property(log => log.CreatedAt).HasColumnName("created_at");
        entity.Property(log => log.SentAt).HasColumnName("sent_at");
        entity.HasOne<DispatchControlRecord>().WithMany().HasForeignKey(log => log.DispatchControlRecordId);
        entity.HasOne<Accord.Domain.Organization.User>().WithMany().HasForeignKey(log => log.RecipientUserId);
        entity.HasIndex(log => new { log.DispatchControlRecordId, log.RecipientUserId, log.Channel }).IsUnique();
        entity.HasIndex(log => new { log.RecipientUserId, log.CreatedAt });
    }
}
