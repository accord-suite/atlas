using Accord.Worker.Email;
using Microsoft.Extensions.Options;
using Xunit;

namespace Accord.Inventory.Tests;

public sealed class MailpitFactAttribute : FactAttribute
{
    public MailpitFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MAILPIT_SMTP_HOST")))
            Skip = "Set MAILPIT_SMTP_HOST to run the local Mailpit SMTP integration test.";
    }
}

public sealed class MailpitSmtpIntegrationTests
{
    [Fact]
    public void SmtpOptionsRequireTlsForRemoteServersAndPairedCredentials()
    {
        Assert.False(new SmtpOptions
        {
            Host = "smtp.example.test",
            FromAddress = "accord@example.test",
            EnableSsl = false
        }.IsValid);
        Assert.False(new SmtpOptions
        {
            Host = "smtp.example.test",
            FromAddress = "accord@example.test",
            UserName = "user",
            EnableSsl = true
        }.IsValid);
        Assert.True(new SmtpOptions
        {
            Host = "127.0.0.1",
            FromAddress = "accord@example.test",
            EnableSsl = false
        }.IsValid);
    }

    [MailpitFact]
    public async Task SmtpDispatcherDeliversToMailpit()
    {
        var host = Environment.GetEnvironmentVariable("MAILPIT_SMTP_HOST")
            ?? throw new InvalidOperationException("MAILPIT_SMTP_HOST is required.");
        var port = int.TryParse(Environment.GetEnvironmentVariable("MAILPIT_SMTP_PORT"), out var configuredPort)
            ? configuredPort
            : 1025;
        var recipient = $"accord-worker-{Guid.NewGuid():N}@example.test";
        var subject = $"Accord Mailpit delivery {Guid.NewGuid():N}";
        var settings = new SmtpOptions
        {
            Host = host,
            Port = port,
            FromAddress = "accord-worker@example.test",
            EnableSsl = false
        };
        Assert.True(settings.IsValid, "Mailpit SMTP settings must be valid.");
        await new SmtpEmailDispatcher(Options.Create(settings)).SendAsync(
            new EmailMessage(Guid.NewGuid().ToString("N"), recipient, subject, "Task 6 SMTP integration check."),
            CancellationToken.None);
    }
}
