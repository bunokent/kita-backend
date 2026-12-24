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
                    BuildResetEmailHtml(user.Email, BuildResetLink(token), token, minutes));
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

    private static string BuildResetEmailHtml(string email, string? link, string token, int minutes)
    {
        var sb = new StringBuilder();
        sb.Append("<div style=\"font-family:Segoe UI,Arial,sans-serif;color:#2B2118;line-height:1.5\">");
        sb.Append("<p>Hi,</p>");
        sb.Append($"<p>We received a request to reset the password for <strong>{System.Net.WebUtility.HtmlEncode(email)}</strong>.</p>");
        if (link is not null)
        {
            sb.Append($"<p><a href=\"{link}\" style=\"display:inline-block;background:#1E5B3A;color:#fff;text-decoration:none;padding:10px 18px;border-radius:6px\">Reset your password</a></p>");
            sb.Append("<p>If the button does not work, copy this reset code into the reset screen:</p>");
        }
        sb.Append($"<p style=\"font-size:18px;letter-spacing:1px\"><strong>{token}</strong></p>");
        sb.Append($"<p>This code expires in {minutes} minutes.</p>");
        sb.Append("<p>If you didn't request this, you can ignore this email — your password stays the same.</p>");
        sb.Append("<p>KITA &middot; Gulayan sa Paaralan</p>");
        sb.Append("</div>");
        return sb.ToString();
    }
}