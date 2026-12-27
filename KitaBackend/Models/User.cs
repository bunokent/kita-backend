namespace KitaBackend.Models;

public class User
{
    public long Id { get; set; }

    public string Email { get; set; } = null!;

    public string? DisplayName { get; set; }

    public string PasswordHash { get; set; } = null!;

    /// <summary>SHA-256 hash of the pending one-time password-reset token, if any.</summary>
    public string? PasswordResetTokenHash { get; set; }

    public DateTimeOffset? PasswordResetTokenExpiresAt { get; set; }

    /// <summary>SHA-256 hash of the pending two-factor authentication token, if any.</summary>
    public string? TwoFactorTokenHash { get; set; }

    public DateTimeOffset? TwoFactorTokenExpiresAt { get; set; }

    /// <summary>
    /// SHA-256 hash of the pending password-change token: the 6-digit email OTP first,
    /// then the short-lived change grant issued after the OTP is verified.
    /// </summary>
    public string? PasswordChangeTokenHash { get; set; }

    public DateTimeOffset? PasswordChangeTokenExpiresAt { get; set; }

    /// <summary>Kept for later, not enforced yet.</summary>
    public string Role { get; set; } = "coordinator";

    public DateTimeOffset CreatedAt { get; set; }
}