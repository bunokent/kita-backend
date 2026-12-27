using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace KitaBackend.Services;

/// <summary>Sends transactional email through the Brevo API. Used for password-reset messages.</summary>
public interface IEmailSender
{
    Task SendAsync(string to, string subject, string htmlBody, string? textBody = null, CancellationToken cancellationToken = default);
}

/// <summary>
/// Brevo HTTP API sender configured through the <c>Brevo</c> section. The API key is a secret and is
/// supplied by environment variable (<c>Brevo__ApiKey</c>), never in appsettings.json.
/// Uses HTTPS (port 443) so it works on Render's free tier where outbound SMTP is blocked.
/// If host or from-address is missing the message is skipped with a warning instead of throwing,
/// so a misconfigured sender never crashes an unrelated request.
/// </summary>
public class BrevoEmailSender(IConfiguration config, ILogger<BrevoEmailSender> logger) : IEmailSender
{
    private const string BrevoApiUrl = "https://api.brevo.com/v3/smtp/email";

    public async Task SendAsync(string to, string subject, string htmlBody, string? textBody = null, CancellationToken cancellationToken = default)
    {
        var apiKey = config["Brevo:ApiKey"];
        var fromEmail = config["Brevo:FromEmail"];
        var fromName = config["Brevo:FromName"] ?? "KITA GPP";

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogWarning(
                "Brevo API key is not configured (Brevo:ApiKey); the message to {To} was not sent.", to);
            return;
        }

        if (string.IsNullOrWhiteSpace(fromEmail))
        {
            logger.LogWarning(
                "Brevo sender email is not configured (Brevo:FromEmail); the message to {To} was not sent.", to);
            return;
        }

        var payload = new Dictionary<string, object>
        {
            ["sender"] = new { name = fromName, email = fromEmail },
            ["to"] = new[] { new { email = to } },
            ["subject"] = subject,
            ["htmlContent"] = htmlBody
        };

        // Include plain-text version for better deliverability and Gmail OTP detection.
        if (!string.IsNullOrWhiteSpace(textBody))
        {
            payload["textContent"] = textBody;
        }

        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var client = new HttpClient();
        client.DefaultRequestHeaders.Add("api-key", apiKey);
        client.DefaultRequestHeaders.Add("accept", "application/json");

        try
        {
            var response = await client.PostAsync(BrevoApiUrl, content, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogError(
                    "Brevo API returned {StatusCode} for {To}: {Body}",
                    response.StatusCode, to, responseBody);
                throw new HttpRequestException(
                    $"Brevo API returned {response.StatusCode}: {responseBody}");
            }

            logger.LogInformation("Sent '{Subject}' to {To} via Brevo API.", subject, to);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send '{Subject}' to {To} via Brevo API.", subject, to);
            throw;
        }
    }
}
