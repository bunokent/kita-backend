namespace KitaBackend.Dtos;

public record LoginRequest(string Email, string Password);

public record LoginResponse(string Token, string Email, string Role, DateTimeOffset ExpiresAt);

public record MeResponse(string Email, string Role, string? DisplayName);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public record ChangeDisplayNameRequest(string DisplayName);

public record ForgotPasswordRequest(string Email);

public record ResetPasswordRequest(string Token, string NewPassword);