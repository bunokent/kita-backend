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
    /// <summary>
    /// First step of sign-in: verifies the password, then emails a 6-digit two-factor token
    /// instead of returning a JWT. The client must call <c>POST /auth/verify-2fa</c> with
    /// that code to complete the login.
    /// </summary>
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

        // Generate a 6-digit numeric code and store its hash.
        var code = GenerateSixDigitCode();
        var minutes = config.GetValue("Auth:TwoFactorTokenMinutes", 10);
        user.TwoFactorTokenHash = HashToken(code);
        user.TwoFactorTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(minutes);
        await db.SaveChangesAsync();

        try
        {
            await emailSender.SendAsync(
                user.Email,
                "Your verification code",
                BuildTwoFactorEmailHtml(user.Email, code, minutes),
                BuildTwoFactorEmailText(user.Email, code, minutes));
        }
        catch
        {
            // Never surface send failures; the error is logged by BrevoEmailSender.
        }

        return Ok(new LoginResponse(
            Token: null,
            Email: user.Email,
            Role: null,
            ExpiresAt: null,
            RequiresVerification: true));
    }

    /// <summary>
    /// Second step of sign-in: verifies the 6-digit email token and issues a JWT.
    /// </summary>
    [HttpPost("verify-2fa")]
    [AllowAnonymous]
    public async Task<IActionResult> Verify2FA(Verify2FARequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Code))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["code"] = ["Email and code are required."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email.ToLower() == email);

        if (user is null || user.TwoFactorTokenHash is null)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["code"] = ["That code is invalid or has expired. Request a new one."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var codeHash = HashToken(request.Code.Trim());
        if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromBase64String(user.TwoFactorTokenHash),
                Convert.FromBase64String(codeHash)))
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["code"] = ["That code is invalid or has expired. Request a new one."] })
            {
                Title = "Some values are invalid.",
            });
        }

        if (user.TwoFactorTokenExpiresAt is null || user.TwoFactorTokenExpiresAt < DateTimeOffset.UtcNow)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["code"] = ["That code is invalid or has expired. Request a new one."] })
            {
                Title = "Some values are invalid.",
            });
        }

        // Clear the token so it cannot be reused.
        user.TwoFactorTokenHash = null;
        user.TwoFactorTokenExpiresAt = null;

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

        var jwt = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                SecurityAlgorithms.HmacSha256));

        await db.SaveChangesAsync();

        // Send a security notification email with login details.
        try
        {
            var loginInfo = ExtractLoginInfo(HttpContext);
            await emailSender.SendAsync(
                user.Email,
                "New sign-in to your KITA account",
                BuildSecurityLoginEmailHtml(user.Email, loginInfo));
        }
        catch
        {
            // Never surface email failures; the error is logged by BrevoEmailSender.
        }

        return Ok(new LoginResponse(
            new JwtSecurityTokenHandler().WriteToken(jwt),
            user.Email,
            user.Role,
            expires,
            RequiresVerification: false));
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

    /// <summary>
    /// Step 1 of the password-change flow: emails a 6-digit verification code to the
    /// signed-in user's address. The code must be verified before a new password
    /// can be set.
    /// </summary>
    [HttpPost("password/request-otp")]
    [Authorize]
    public async Task<IActionResult> RequestPasswordOtp()
    {
        var user = await CurrentUserAsync(track: true);
        if (user is null)
        {
            return Unauthorized();
        }

        var code = GenerateSixDigitCode();
        var minutes = config.GetValue("Auth:PasswordChangeOtpMinutes", 10);
        user.PasswordChangeTokenHash = HashToken(code);
        user.PasswordChangeTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(minutes);
        await db.SaveChangesAsync();

        try
        {
            await emailSender.SendAsync(
                user.Email,
                "Your KITA password change code",
                BuildPasswordChangeOtpEmailHtml(user.Email, code, minutes),
                BuildPasswordChangeOtpEmailText(user.Email, code, minutes));
        }
        catch
        {
            // Never surface send failures to the caller; the error is logged by BrevoEmailSender.
        }

        return Ok(new { message = "If the account is active, a verification code is on its way." });
    }

    /// <summary>
    /// Step 2: verifies the emailed code. On success the code is exchanged for a
    /// short-lived change grant that authorizes setting the new password.
    /// </summary>
    [HttpPost("password/verify-otp")]
    [Authorize]
    public async Task<IActionResult> VerifyPasswordOtp(VerifyPasswordOtpRequest request)
    {
        var user = await CurrentUserAsync(track: true);
        if (user is null)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.Code) || user.PasswordChangeTokenHash is null)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["code"] = ["Enter the 6-digit code from your email."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var codeHash = HashToken(request.Code.Trim());
        if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromBase64String(user.PasswordChangeTokenHash),
                Convert.FromBase64String(codeHash))
            || user.PasswordChangeTokenExpiresAt is null
            || user.PasswordChangeTokenExpiresAt < DateTimeOffset.UtcNow)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["code"] = ["That code is invalid or has expired. Request a new one."] })
            {
                Title = "Some values are invalid.",
            });
        }

        // Exchange the verified code for a short-lived change grant so the new
        // password can be submitted in a separate step. The raw grant is returned
        // once; only its hash is stored.
        var grant = GenerateResetToken();
        var grantMinutes = config.GetValue("Auth:PasswordChangeGrantMinutes", 5);
        user.PasswordChangeTokenHash = HashToken(grant);
        user.PasswordChangeTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(grantMinutes);
        await db.SaveChangesAsync();

        return Ok(new PasswordChangeVerificationResponse(grant));
    }

    /// <summary>
    /// Step 3: sets the new password, authorized by the change grant issued after
    /// OTP verification. Sends the usual password-changed security notification.
    /// </summary>
    [HttpPost("password/change")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        var user = await CurrentUserAsync(track: true);
        if (user is null)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.ChangeToken) || user.PasswordChangeTokenHash is null)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["change_token"] = ["Verify the emailed code first."] })
            {
                Title = "Some values are invalid.",
            });
        }

        var grantHash = HashToken(request.ChangeToken.Trim());
        if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromBase64String(user.PasswordChangeTokenHash),
                Convert.FromBase64String(grantHash))
            || user.PasswordChangeTokenExpiresAt is null
            || user.PasswordChangeTokenExpiresAt < DateTimeOffset.UtcNow)
        {
            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["change_token"] = ["Your verification expired. Request a new code."] })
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
        // A password change invalidates pending reset and change tokens.
        user.PasswordResetTokenHash = null;
        user.PasswordResetTokenExpiresAt = null;
        user.PasswordChangeTokenHash = null;
        user.PasswordChangeTokenExpiresAt = null;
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

    /// <summary>Generates a cryptographically random 6-digit numeric code (000000–999999).</summary>
    private static string GenerateSixDigitCode()
    {
        return RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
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

    /// <summary>
    /// Two-factor sign-in email. Shows the 6-digit code in a prominent, selectable block
    /// so the user can copy it easily. Styled to match the KITA premium email theme.
    /// Optimized for Gmail's automatic OTP detection: code is continuous, isolated, and
    /// formatted as a single unspaced block.
    /// </summary>
    private static string BuildTwoFactorEmailHtml(string email, string code, int minutes)
    {
        var content = new StringBuilder();
        content.Append($"<h1 style=\"margin:0 0 14px 0;font-family:{EmailFont};font-size:24px;line-height:1.3;font-weight:700;color:#2B2118;\">Your sign-in code</h1>");
        content.Append($"<p style=\"margin:0 0 20px 0;font-family:{EmailFont};font-size:15px;line-height:1.65;color:#5C5245;\">Your verification code is:</p>");

        // The code display block: styled card with the 6 digits as a single continuous block.
        // Gmail's heuristic looks for isolated, unspaced numeric codes to trigger the copy button.
        content.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:0 0 24px 0;width:100%;\">");
        content.Append("<tr><td align=\"center\">");
        content.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background-color:#F2F5EE;border:2px solid #1E5B3A;border-radius:14px;padding:24px 32px;\">");
        content.Append("<tr><td align=\"center\">");
        // Single continuous block with no spaces or splits between digits.
        content.Append($"<span style=\"font-family:'Courier New',Courier,monospace;font-size:36px;font-weight:700;letter-spacing:8px;color:#1E5B3A;\">{code}</span>");
        content.Append("</td></tr>");
        content.Append("</table>");
        content.Append("</td></tr>");
        content.Append("</table>");

        content.Append($"<p style=\"margin:0 0 20px 0;font-family:{EmailFont};font-size:14px;line-height:1.6;color:#5C5245;\">Enter this code to finish signing in to <strong style=\"color:#2B2118;\">{System.Net.WebUtility.HtmlEncode(email)}</strong>.</p>");

        content.Append($"<p style=\"margin:0 0 6px 0;font-family:{EmailFont};font-size:13px;line-height:1.6;color:#9A8D7C;\">This code expires in {minutes} minutes.</p>");
        content.Append($"<p style=\"margin:0;font-family:{EmailFont};font-size:13px;line-height:1.6;color:#9A8D7C;\">If you didn't try to sign in, you can ignore this email — your account stays secure.</p>");

        return BuildEmailShell(
            "Your verification code",
            $"Your sign-in code is {code}. It expires in {minutes} minutes.",
            content.ToString());
    }

    /// <summary>Plain-text version of the 2FA email for Gmail OTP detection.</summary>
    private static string BuildTwoFactorEmailText(string email, string code, int minutes)
    {
        return $@"Your sign-in code

Your verification code is: {code}

Enter this code to finish signing in to {email}.

This code expires in {minutes} minutes.

If you didn't try to sign in, you can ignore this email — your account stays secure.";
    }

    /// <summary>
    /// Password-change verification email. Same premium shell and Gmail-friendly
    /// continuous code block as the sign-in code email, with copy for the
    /// password-change context.
    /// </summary>
    private static string BuildPasswordChangeOtpEmailHtml(string email, string code, int minutes)
    {
        var content = new StringBuilder();
        content.Append($"<h1 style=\"margin:0 0 14px 0;font-family:{EmailFont};font-size:24px;line-height:1.3;font-weight:700;color:#2B2118;\">Your password change code</h1>");
        content.Append($"<p style=\"margin:0 0 20px 0;font-family:{EmailFont};font-size:15px;line-height:1.65;color:#5C5245;\">Your verification code is:</p>");

        // Single continuous, unspaced code block so Gmail can offer its copy button.
        content.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:0 0 24px 0;width:100%;\">");
        content.Append("<tr><td align=\"center\">");
        content.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background-color:#F2F5EE;border:2px solid #1E5B3A;border-radius:14px;padding:24px 32px;\">");
        content.Append("<tr><td align=\"center\">");
        content.Append($"<span style=\"font-family:'Courier New',Courier,monospace;font-size:36px;font-weight:700;letter-spacing:8px;color:#1E5B3A;\">{code}</span>");
        content.Append("</td></tr>");
        content.Append("</table>");
        content.Append("</td></tr>");
        content.Append("</table>");

        content.Append($"<p style=\"margin:0 0 20px 0;font-family:{EmailFont};font-size:14px;line-height:1.6;color:#5C5245;\">Enter this code to change the password for <strong style=\"color:#2B2118;\">{System.Net.WebUtility.HtmlEncode(email)}</strong>.</p>");

        content.Append($"<p style=\"margin:0 0 6px 0;font-family:{EmailFont};font-size:13px;line-height:1.6;color:#9A8D7C;\">This code expires in {minutes} minutes.</p>");
        content.Append($"<p style=\"margin:0;font-family:{EmailFont};font-size:13px;line-height:1.6;color:#9A8D7C;\">If you didn't request this, you can ignore this email. Your password stays the same.</p>");

        return BuildEmailShell(
            "Your password change code",
            $"Your password change code is {code}. It expires in {minutes} minutes.",
            content.ToString());
    }

    /// <summary>Plain-text version of the password-change email for Gmail OTP detection.</summary>
    private static string BuildPasswordChangeOtpEmailText(string email, string code, int minutes)
    {
        return $@"Your password change code

Your verification code is: {code}

Enter this code to change the password for {email}.

This code expires in {minutes} minutes.

If you didn't request this, you can ignore this email. Your password stays the same.";
    }

    /// <summary>
    /// Security notification sent after a successful sign-in. Shows the device, browser,
    /// IP address, and timestamp so the user can spot unfamiliar logins.
    /// </summary>
    private static string BuildSecurityLoginEmailHtml(string email, LoginInfo info)
    {
        var content = new StringBuilder();
        content.Append($"<h1 style=\"margin:0 0 14px 0;font-family:{EmailFont};font-size:24px;line-height:1.3;font-weight:700;color:#2B2118;\">New sign-in detected</h1>");
        content.Append($"<p style=\"margin:0 0 28px 0;font-family:{EmailFont};font-size:15px;line-height:1.65;color:#5C5245;\">Your KITA account (<strong style=\"color:#2B2118;\">{System.Net.WebUtility.HtmlEncode(email)}</strong>) was just accessed. Here are the details:</p>");

        // Details card: a clean table with rows for each piece of info.
        content.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:0 0 28px 0;width:100%;background-color:#F2F5EE;border-radius:12px;overflow:hidden;\">");

        // Build rows, tracking the last one to remove its bottom border.
        var rows = new List<(string label, string value)>
        {
            ("Time", info.Timestamp),
            ("Device", info.Device),
            ("Browser", info.Browser),
            ("Operating system", info.OperatingSystem),
            ("IP address", info.IpAddress),
        };
        if (!string.IsNullOrEmpty(info.Location))
        {
            rows.Add(("Location", info.Location));
        }

        for (int i = 0; i < rows.Count; i++)
        {
            var (label, value) = rows[i];
            var border = i < rows.Count - 1 ? "border-bottom:1px solid #E1EEE3;" : "";
            content.Append("<tr>");
            content.Append($"<td style=\"padding:14px 20px;font-family:{EmailFont};font-size:13px;font-weight:600;color:#5C5245;{border}width:120px;vertical-align:top;\">{label}</td>");
            content.Append($"<td style=\"padding:14px 20px;font-family:{EmailFont};font-size:14px;color:#2B2118;{border}\">{System.Net.WebUtility.HtmlEncode(value)}</td>");
            content.Append("</tr>");
        }

        content.Append("</table>");

        content.Append($"<p style=\"margin:0 0 20px 0;font-family:{EmailFont};font-size:14px;line-height:1.6;color:#5C5245;\">If this was you, no further action is needed. Your account is secure.</p>");
        content.Append($"<p style=\"margin:0 0 20px 0;font-family:{EmailFont};font-size:14px;line-height:1.6;color:#5C5245;\"><strong style=\"color:#B23A2F;\">If you don't recognize this sign-in</strong>, change your password immediately and contact your school administrator.</p>");
        content.Append($"<p style=\"margin:0;font-family:{EmailFont};font-size:12px;line-height:1.6;color:#9A8D7C;\">This is an automated security notification. Please do not reply to this email.</p>");

        return BuildEmailShell(
            "New sign-in to your KITA account",
            $"Your account was accessed from {info.Device} on {info.Browser}.",
            content.ToString());
    }

    /// <summary>Captured login metadata for the security notification email.</summary>
    private record LoginInfo(
        string Timestamp,
        string Device,
        string Browser,
        string OperatingSystem,
        string IpAddress,
        string? Location);

    /// <summary>
    /// Extracts login metadata from the current HTTP request: IP address, browser,
    /// operating system, and device type. Uses X-Forwarded-For for proxied requests.
    /// </summary>
    private LoginInfo ExtractLoginInfo(HttpContext context)
    {
        var now = DateTimeOffset.UtcNow;
        var timestamp = now.ToString("MMMM d, yyyy 'at' h:mm:ss tt tt",
            System.Globalization.CultureInfo.InvariantCulture) + " UTC";

        // IP address: prefer X-Forwarded-For (first hop) for proxied requests.
        var ipAddress = context.Request.Headers["X-Forwarded-For"].FirstOrDefault()
            ?.Split(',')[0].Trim();
        if (string.IsNullOrEmpty(ipAddress))
        {
            ipAddress = context.Connection.RemoteIpAddress?.ToString() ?? "Unknown";
        }

        // Parse User-Agent for browser, OS, and device type.
        var userAgent = context.Request.Headers["User-Agent"].ToString();
        var (browser, os, device) = ParseUserAgent(userAgent);

        // Location: placeholder for future geolocation service integration.
        string? location = null;

        return new LoginInfo(timestamp, device, browser, os, ipAddress, location);
    }

    /// <summary>
    /// Lightweight User-Agent parser. Extracts browser name/version, operating system,
    /// and device type (Desktop, Mobile, Tablet). No external dependencies.
    /// </summary>
    private static (string browser, string os, string device) ParseUserAgent(string userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return ("Unknown", "Unknown", "Unknown");
        }

        var ua = userAgent.ToLowerInvariant();

        // Browser detection (order matters: Edge before Chrome, Chrome before Safari).
        string browser = "Unknown";
        if (ua.Contains("edg/") || ua.Contains("edge/"))
        {
            browser = "Edge";
        }
        else if (ua.Contains("chrome/") && !ua.Contains("chromium"))
        {
            browser = "Chrome";
        }
        else if (ua.Contains("safari/") && !ua.Contains("chrome"))
        {
            browser = "Safari";
        }
        else if (ua.Contains("firefox/"))
        {
            browser = "Firefox";
        }
        else if (ua.Contains("opera") || ua.Contains("opr/"))
        {
            browser = "Opera";
        }

        // Extract browser version.
        var browserVersion = ExtractVersion(ua, browser.ToLowerInvariant());
        if (!string.IsNullOrEmpty(browserVersion))
        {
            browser += " " + browserVersion;
        }

        // Operating system detection.
        string os = "Unknown";
        if (ua.Contains("windows nt 10"))
        {
            os = "Windows 10/11";
        }
        else if (ua.Contains("windows nt 6.3"))
        {
            os = "Windows 8.1";
        }
        else if (ua.Contains("windows nt 6.2"))
        {
            os = "Windows 8";
        }
        else if (ua.Contains("windows"))
        {
            os = "Windows";
        }
        else if (ua.Contains("mac os x") || ua.Contains("macintosh"))
        {
            os = "macOS";
        }
        else if (ua.Contains("android"))
        {
            os = "Android";
        }
        else if (ua.Contains("iphone") || ua.Contains("ipad") || ua.Contains("ios"))
        {
            os = "iOS";
        }
        else if (ua.Contains("linux"))
        {
            os = "Linux";
        }

        // Device type detection.
        string device = "Desktop";
        if (ua.Contains("mobile") || ua.Contains("android") && !ua.Contains("tablet"))
        {
            device = "Mobile";
        }
        else if (ua.Contains("tablet") || ua.Contains("ipad"))
        {
            device = "Tablet";
        }
        else if (ua.Contains("iphone") || ua.Contains("ipod"))
        {
            device = "Mobile";
        }

        return (browser, os, device);
    }

    /// <summary>Extracts a version number following the browser name in a User-Agent string.</summary>
    private static string? ExtractVersion(string userAgent, string browserName)
    {
        var index = userAgent.IndexOf(browserName, StringComparison.Ordinal);
        if (index < 0) return null;

        var after = userAgent[(index + browserName.Length)..].TrimStart('/');
        var versionEnd = after.IndexOfAny([' ', ';', ')']);
        if (versionEnd < 0) versionEnd = after.Length;

        var version = after[..versionEnd].Trim();
        // Only return if it looks like a version number (starts with digit).
        return version.Length > 0 && char.IsDigit(version[0]) ? version : null;
    }
}