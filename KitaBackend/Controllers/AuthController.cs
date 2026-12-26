using System.Security.Cryptography;
using System.Text;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using KitaBackend.Data;
using KitaBackend.Dtos;
using KitaBackend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace KitaBackend.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    AppDbContext db,
    IConfiguration config,
    IEmailSender emailSender) : ControllerBase
{
    /// <summary>Sign in with email and password. One coordinator account; no registration.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["email"] = ["Email and password are required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email.ToLower() == email);

        if (user is null || !PasswordHasher.Verify(request.Password, user.PasswordHash))
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid email or password.",
            });
        }

        var key = config["Jwt:Key"]
            ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = config["Jwt:Issuer"] ?? "kita";
        var audience = config["Jwt:Audience"] ?? "kita-web";
        var expiresHours = config.GetValue("Jwt:ExpiresHours", 8);

        var expires = DateTimeOffset.UtcNow.AddHours(expiresHours);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                SecurityAlgorithms.HmacSha256));

        return Ok(new LoginResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            user.Email,
            user.Role,
            expires));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me()
    {
        var user = await CurrentUserAsync();
        if (user is null)
        {
            return Unauthorized();
        }

        return Ok(new MeResponse(user.Email, user.Role, user.DisplayName));
    }

    [HttpPut("display-name")]
    [Authorize]
    public async Task<IActionResult> ChangeDisplayName(ChangeDisplayNameRequest request)
    {
        var user = await CurrentUserAsync(track: true);
        if (user is null)
        {
            return Unauthorized();
        }

        var displayName = request.DisplayName?.Trim() ?? "";
        if (displayName.Length > 100)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["display_name"] = ["Name must be 100 characters or less."] })
            {
                Title = "Some values are invalid.",
            });
        }

        user.DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName;
        await db.SaveChangesAsync();
        return Ok(new MeResponse(user.Email, user.Role, user.DisplayName));
    }

    /// <summary>Change the signed-in user's password. Requires the current password.</summary>
    [HttpPut("password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        var user = await CurrentUserAsync(track: true);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!PasswordHasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["current_password"] = ["Current password is incorrect."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 8)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["new_password"] = ["New password must be at least 8 characters."] })
            {
                Title = "Some values are invalid.",
            });
        }

        user.PasswordHash = PasswordHasher.Hash(request.NewPassword);
        // A password change invalidates any pending reset token.
        user.PasswordResetTokenHash = null;
        user.PasswordResetTokenExpiresAt = null;
        await db.SaveChangesAsync();

        try
        {
            await emailSender.SendAsync(
                user.Email,
                "Your KITA password was changed",
                BuildPasswordChangedEmailHtml(user.Email, DateTimeOffset.UtcNow));
        }
        catch
        {
            // Never surface send failures to the caller; the error is logged by BrevoEmailSender.
        }

        return NoContent();
    }

    /// <summary>
    /// Starts a password reset. Always returns the same response so the endpoint does not
    /// reveal whether an account exists for the given email.
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request)
    {
        var email = request.Email?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["email"] = ["Email is required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Email.ToLower() == email);
        if (user is not null)
        {
            var minutes = config.GetValue("Auth:ResetTokenMinutes", 60);
            var token = GenerateResetToken();
            user.PasswordResetTokenHash = HashToken(token);
            user.PasswordResetTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(minutes);
            await db.SaveChangesAsync();

            try
            {
                await emailSender.SendAsync(
                    user.Email,
                    "Reset your KITA password",
                    BuildResetEmailHtml(user.Email, BuildResetLink(token), minutes));
            }
            catch
            {
                // Never surface send failures or account existence to the caller; the error is logged.
            }
        }

        return Ok(new
        {
            message = "If an account exists for that email, a password reset link is on its way.",
        });
    }

    /// <summary>Completes a password reset using the token from the email.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["token"] = ["Reset token is required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 8)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["new_password"] = ["New password must be at least 8 characters."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var tokenHash = HashToken(request.Token.Trim());
        var user = await db.Users.FirstOrDefaultAsync(u => u.PasswordResetTokenHash == tokenHash);
        if (user is null || user.PasswordResetTokenExpiresAt is null ||
            user.PasswordResetTokenExpiresAt < DateTimeOffset.UtcNow)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["token"] = ["That reset link is invalid or has expired. Request a new one."] })
            {
                Title = "Some values are invalid.",
            });
        }

        user.PasswordHash = PasswordHasher.Hash(request.NewPassword);
        user.PasswordResetTokenHash = null;
        user.PasswordResetTokenExpiresAt = null;
        await db.SaveChangesAsync();

        try
        {
            await emailSender.SendAsync(
                user.Email,
                "Your KITA password was changed",
                BuildPasswordChangedEmailHtml(user.Email, DateTimeOffset.UtcNow));
        }
        catch
        {
            // Never surface send failures to the caller; the error is logged by BrevoEmailSender.
        }

        return NoContent();
    }

    private async Task<Models.User?> CurrentUserAsync(bool track = false)
    {
        var subject = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!long.TryParse(subject, out var id))
        {
            return null;
        }

        var query = track ? db.Users : db.Users.AsNoTracking();
        return await query.SingleOrDefaultAsync(u => u.Id == id);
    }

    private static string GenerateResetToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    private static string HashToken(string token)
    {
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private string? BuildResetLink(string token)
    {
        var frontendUrl = config["App:FrontendUrl"];
        if (string.IsNullOrWhiteSpace(frontendUrl))
        {
            return null;
        }

        return $"{frontendUrl.TrimEnd('/')}/reset-password?token={Uri.EscapeDataString(token)}";
    }

    // Shared email typography. A system stack keeps every mail client consistent.
    private const string EmailFont = "-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,'Helvetica Neue',Arial,sans-serif";

    // Brand mark served from the frontend. Referenced by absolute URL because email
    // clients cannot load bundled or relative assets.
    private const string KitaLogoUrl = "https://kita.bunokent.site/kita-logo.svg";

    /// <summary>
    /// Minimal, premium email shell: a soft paper background, one white card, a single
    /// green accent, and generous space. Shared by every KITA transactional email.
    /// </summary>
    private static string BuildEmailShell(string title, string preheader, string content)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>");
        sb.Append("<html lang=\"en\">");
        sb.Append("<head>");
        sb.Append("<meta charset=\"utf-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.Append($"<title>{System.Net.WebUtility.HtmlEncode(title)}</title>");
        sb.Append("</head>");
        sb.Append("<body style=\"margin:0;padding:0;background-color:#F6F4F1;\">");
        // Hidden preheader text shown in the inbox preview line.
        sb.Append($"<div style=\"display:none;max-height:0;overflow:hidden;mso-hide:all;\">{System.Net.WebUtility.HtmlEncode(preheader)}</div>");
        sb.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background-color:#F6F4F1;\">");
        sb.Append("<tr><td align=\"center\" style=\"padding:48px 20px;\">");
        // Card.
        sb.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"max-width:520px;width:100%;background-color:#ffffff;border:1px solid #EAE4DA;border-radius:16px;\">");
        // Brand mark: logo icon above the wordmark. Some clients (Gmail) block SVG, so
        // the KITA wordmark below acts as the fallback when the icon cannot render.
        sb.Append("<tr><td align=\"center\" style=\"padding:40px 40px 0 40px;\">");
        sb.Append($"<img src=\"{KitaLogoUrl}\" alt=\"KITA\" width=\"60\" height=\"60\" style=\"display:block;margin:0 auto 12px auto;border:0;outline:none;text-decoration:none;-ms-interpolation-mode:bicubic;\">");
        sb.Append($"<span style=\"font-family:{EmailFont};font-size:14px;font-weight:700;letter-spacing:3px;color:#1E5B3A;\">KITA</span>");
        sb.Append("</td></tr>");
        // Content.
        sb.Append("<tr><td style=\"padding:32px 40px 44px 40px;\">");
        sb.Append(content);
        sb.Append("</td></tr>");
        sb.Append("</table>");
        // Footer.
        sb.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"max-width:520px;width:100%;\">");
        sb.Append("<tr><td align=\"center\" style=\"padding:22px 20px 0 20px;\">");
        sb.Append($"<span style=\"font-family:{EmailFont};font-size:12px;letter-spacing:0.5px;color:#9A8D7C;\">KITA &middot; Gulayan sa Paaralan</span>");
        sb.Append("</td></tr>");
        sb.Append("</table>");
        sb.Append("</td></tr>");
        sb.Append("</table>");
        sb.Append("</body>");
        sb.Append("</html>");
        return sb.ToString();
    }

    /// <summary>Password-reset email. One clear action: the reset button.</summary>
    private static string BuildResetEmailHtml(string email, string? link, int minutes)
    {
        var content = new StringBuilder();
        content.Append($"<h1 style=\"margin:0 0 14px 0;font-family:{EmailFont};font-size:24px;line-height:1.3;font-weight:700;color:#2B2118;\">Reset your password</h1>");
        content.Append($"<p style=\"margin:0 0 30px 0;font-family:{EmailFont};font-size:15px;line-height:1.65;color:#5C5245;\">We received a request to reset the password for <strong style=\"color:#2B2118;\">{System.Net.WebUtility.HtmlEncode(email)}</strong>.</p>");
        if (link is not null)
        {
            content.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:0 0 30px 0;\">");
            content.Append("<tr><td align=\"center\" style=\"background-color:#1E5B3A;border-radius:10px;\">");
            content.Append($"<a href=\"{link}\" style=\"display:inline-block;padding:14px 34px;font-family:{EmailFont};font-size:15px;font-weight:600;color:#ffffff;text-decoration:none;\">Reset your password</a>");
            content.Append("</td></tr>");
            content.Append("</table>");
        }
        content.Append($"<p style=\"margin:0 0 6px 0;font-family:{EmailFont};font-size:13px;line-height:1.6;color:#9A8D7C;\">This link expires in {minutes} minutes.</p>");
        content.Append($"<p style=\"margin:0;font-family:{EmailFont};font-size:13px;line-height:1.6;color:#9A8D7C;\">If you didn't request this, you can ignore this email — your password stays the same.</p>");
        return BuildEmailShell("Reset your KITA password", $"Reset the password for {email}. This link expires in {minutes} minutes.", content.ToString());
    }

    /// <summary>Security notification sent after a password change.</summary>
    private static string BuildPasswordChangedEmailHtml(string email, DateTimeOffset changedAt)
    {
        var formattedTime = changedAt.ToString("MMMM d, yyyy 'at' h:mm tt",
            System.Globalization.CultureInfo.InvariantCulture) + " UTC";

        var content = new StringBuilder();
        content.Append($"<h1 style=\"margin:0 0 14px 0;font-family:{EmailFont};font-size:24px;line-height:1.3;font-weight:700;color:#2B2118;\">Your password was changed</h1>");
        content.Append($"<p style=\"margin:0 0 24px 0;font-family:{EmailFont};font-size:15px;line-height:1.65;color:#5C5245;\">The password for <strong style=\"color:#2B2118;\">{System.Net.WebUtility.HtmlEncode(email)}</strong> was updated on <strong style=\"color:#2B2118;\">{formattedTime}</strong>. If this was you, no further action is needed.</p>");
        content.Append($"<p style=\"margin:0 0 20px 0;font-family:{EmailFont};font-size:14px;line-height:1.6;color:#5C5245;\">If you didn't make this change, reset your password right away or contact your school administrator.</p>");
        content.Append($"<p style=\"margin:0;font-family:{EmailFont};font-size:12px;line-height:1.6;color:#9A8D7C;\">This is an automated security notification. Please do not reply to this email.</p>");
        return BuildEmailShell("Your KITA password was changed", $"The password for {email} was updated on {formattedTime}.", content.ToString());
    }
}