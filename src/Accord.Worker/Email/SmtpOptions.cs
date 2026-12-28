using System.Net;
using System.Net.Mail;

namespace Accord.Worker.Email;

public sealed class SmtpOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public bool EnableSsl { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 30;

    public bool IsValid =>
        Host is { Length: <= 255 } && !string.IsNullOrWhiteSpace(Host) &&
        Port is >= 1 and <= 65535 &&
        FromAddress is { Length: <= 256 } && IsAddress(FromAddress) &&
        UserName is { Length: <= 256 } && Password is { Length: <= 2048 } &&
        ((string.IsNullOrEmpty(UserName) && string.IsNullOrEmpty(Password)) ||
         (!string.IsNullOrWhiteSpace(UserName) && !string.IsNullOrEmpty(Password))) &&
        (EnableSsl || (string.IsNullOrEmpty(UserName) && string.IsNullOrEmpty(Password) && IsLoopback(Host))) &&
        TimeoutSeconds is >= 1 and <= 120;

    private static bool IsLoopback(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);

    private static bool IsAddress(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        try
        {
            return new MailAddress(value).Address.Equals(value, StringComparison.OrdinalIgnoreCase);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
