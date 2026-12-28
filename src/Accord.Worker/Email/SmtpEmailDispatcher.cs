using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace Accord.Worker.Email;

public sealed class SmtpEmailDispatcher(IOptions<SmtpOptions> options) : IEmailDispatcher
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var email = new MailMessage(settings.FromAddress, message.Recipient, message.Subject, message.Body)
        {
            IsBodyHtml = false
        };
        email.Headers.Add("Message-ID", $"<{message.NotificationId}@accord>");
        using var client = new SmtpClient(settings.Host, settings.Port)
        {
            EnableSsl = settings.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Timeout = checked(settings.TimeoutSeconds * 1000)
        };
        if (!string.IsNullOrEmpty(settings.UserName))
            client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        await client.SendMailAsync(email, timeout.Token);
    }
}
