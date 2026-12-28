namespace Accord.Worker.Email;

public sealed record EmailMessage(string NotificationId, string Recipient, string Subject, string Body);

public interface IEmailDispatcher
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
