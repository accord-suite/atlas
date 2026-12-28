using Accord.Domain.Inventory;
using Accord.Worker.Notifications;

namespace Accord.Worker.PublicStatus;

public sealed class DispatchRecordProcessor(
    DispatchNotificationProcessor notifications,
    PublicStatusPublicationProcessor publicStatus)
{
    public Task ProcessAsync(DispatchControlRecord record, CancellationToken cancellationToken) =>
        record.EventType == "public-status.publish"
            ? publicStatus.ProcessAsync(cancellationToken)
            : notifications.ProcessAsync(record, cancellationToken);
}
