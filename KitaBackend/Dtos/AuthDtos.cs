namespace KitaBackend.Dtos;

public record LoginRequest(string Email, string Password);

/// <summary>
/// Returned after a correct password. When <see cref="RequiresVerification"/> is true the
/// client must collect the 6-digit email token and call <c>POST /auth/verify-2fa</c>.
/// </summary>
public record LoginResponse(
    string? Token,
    string Email,
    string? Role,
    DateTimeOffset? ExpiresAt,
    bool RequiresVerification);

/// <summary>Body for <c>POST /auth/verify-2fa</c>.</summary>
public record Verify2FARequest(string Email, string Code);

public record MeResponse(string Email, string Role, string? DisplayName);

/// <summary>Body for <c>POST /auth/password/verify-otp</c>: the 6-digit email code.</summary>
public record VerifyPasswordOtpRequest(string Code);

/// <summary>
/// Returned after the OTP verifies. <see cref="ChangeToken"/> is a short-lived grant
/// (stored hashed on the user) that authorizes the password change that follows.
/// </summary>
public record PasswordChangeVerificationResponse(string ChangeToken);

/// <summary>Body for <c>POST /auth/password/change</c>, authorized by the change token.</summary>
public record ChangePasswordRequest(string ChangeToken, string NewPassword);

public record ChangeDisplayNameRequest(string DisplayName);

public record ForgotPasswordRequest(string Email);

public record ResetPasswordRequest(string Token, string NewPassword);