namespace SmartCRM.Core.DTOs.Auth;

/// <summary>A user as the administrator sees it on the Users page.</summary>
public record ManagedUserDto(
    string Id,
    string Email,
    string FullName,
    string Role,
    bool IsActive,
    bool IsLockedOut,
    DateTime CreatedAt
);

/// <summary>The administrator sets a temporary password and hands it over outside the CRM.</summary>
public record CreateUserRequest(string Email, string FullName, string Role, string Password);

public record UpdateUserRequest(string? FullName, string? Role, bool? IsActive);

public record ResetPasswordRequest(string Password);
