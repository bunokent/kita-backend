using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace KitaBackend.Services;

/// <summary>Sends transactional email over SMTP. Used for password-reset messages.</summary>
public interface IEmailSender
{
    Task SendAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default);
}

/// <summary>
/// SMTP sender configured through the <c>Smtp</c> section. The password is a secret and is
/// supplied by environment variable (<c>Smtp__Password</c>), never in appsettings.json.
/// If host or from-address is missing the message is skipped with a warning instead of throwing,
/// so a misconfigured sender never crashes an unrelated request.
/// </summary>
public class SmtpEmailSender(IConfiguration config, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        var host = config["Smtp:Host"];
        var from = config["Smtp:From"];

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
        {
            logger.LogWarning(
                "SMTP is not configured (Smtp:Host / Smtp:From); the message to {To} was not sent.", to);
            return;
        }

        var port = config.GetValue("Smtp:Port", 587);
        var username = config["Smtp:Username"];
        var password = config["Smtp:Password"];
        var fromName = config["Smtp:FromName"];
        var useStartTls = config.GetValue("Smtp:UseStartTls", true);

        var message = new MimeMessage();
        message.From.Add(string.IsNullOrWhiteSpace(fromName)
            ? MailboxAddress.Parse(from)
            : new MailboxAddress(fromName, from));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var client = new SmtpClient();
        try
        {
            var socketOptions = useStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;
            await client.ConnectAsync(host, port, socketOptions, cancellationToken);
            if (!string.IsNullOrWhiteSpace(username))
            {
                await client.AuthenticateAsync(username, password ?? string.Empty, cancellationToken);
            }
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(quit: true, cancellationToken);
            logger.LogInformation("Sent '{Subject}' to {To}.", subject, to);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send '{Subject}' to {To}.", subject, to);
            throw;
        }
    }
}