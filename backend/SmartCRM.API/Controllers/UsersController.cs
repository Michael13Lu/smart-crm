using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCRM.Core.DTOs.Auth;
using SmartCRM.Core.Entities;
using SmartCRM.Infrastructure.Data;

namespace SmartCRM.API.Controllers;

/// <summary>
/// User management for administrators: invite people, give them a role, disable them, reset a password.
/// Guards: an administrator cannot lock themselves out, and the last active administrator always stays.
/// </summary>
[ApiController]
[Route("api/users")]
[Authorize(Roles = "Admin")]
public class UsersController(UserManager<ApplicationUser> userManager) : ControllerBase
{
    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)!;

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ManagedUserDto>>> GetAll()
    {
        var users = await userManager.Users.OrderBy(u => u.FullName).ToListAsync();
        var result = new List<ManagedUserDto>(users.Count);
        foreach (var user in users) result.Add(await ToDto(user));
        return Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<ManagedUserDto>> Create([FromBody] CreateUserRequest request)
    {
        var email = request.Email?.Trim() ?? "";
        var fullName = request.FullName?.Trim() ?? "";
        if (email.Length == 0 || fullName.Length == 0)
            return BadRequest(new { message = "Email and name are required." });
        if (!DbSeeder.Roles.Contains(request.Role))
            return BadRequest(new { message = $"Valid roles: {string.Join(", ", DbSeeder.Roles)}" });
        if (await userManager.FindByEmailAsync(email) is not null)
            return Conflict(new { message = "A user with this email already exists." });

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            EmailConfirmed = true,
        };
        var created = await userManager.CreateAsync(user, request.Password ?? "");
        if (!created.Succeeded) return BadRequest(new { message = Describe(created) });

        await userManager.AddToRoleAsync(user, request.Role);
        return Created($"/api/users/{user.Id}", await ToDto(user));
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<ManagedUserDto>> Update(string id, [FromBody] UpdateUserRequest request)
    {
        var user = await userManager.FindByIdAsync(id);
        if (user is null) return NotFound();

        var isSelf = user.Id == CurrentUserId;
        var currentRoles = await userManager.GetRolesAsync(user);
        var isAdmin = currentRoles.Contains("Admin");
        var losesAdmin = isAdmin && (
            (request.Role is not null && request.Role != "Admin") || request.IsActive == false);

        if (request.Role is not null && !DbSeeder.Roles.Contains(request.Role))
            return BadRequest(new { message = $"Valid roles: {string.Join(", ", DbSeeder.Roles)}" });
        if (isSelf && losesAdmin)
            return BadRequest(new { message = "You cannot remove your own administrator access or disable yourself." });
        if (losesAdmin && user.IsActive && await ActiveAdminCount() <= 1)
            return BadRequest(new { message = "This is the last active administrator. Make someone else an administrator first." });

        if (request.FullName is not null)
        {
            var name = request.FullName.Trim();
            if (name.Length == 0) return BadRequest(new { message = "Name cannot be empty." });
            user.FullName = name;
        }

        if (request.IsActive is bool active && active != user.IsActive)
        {
            user.IsActive = active;
            if (active) await userManager.SetLockoutEndDateAsync(user, null);
        }

        var updated = await userManager.UpdateAsync(user);
        if (!updated.Succeeded) return BadRequest(new { message = Describe(updated) });

        if (request.Role is not null && !(currentRoles.Count == 1 && currentRoles[0] == request.Role))
        {
            await userManager.RemoveFromRolesAsync(user, currentRoles);
            await userManager.AddToRoleAsync(user, request.Role);
        }

        return Ok(await ToDto(user));
    }

    /// <summary>Sets a new password chosen by the administrator and lifts a lockout.</summary>
    [HttpPost("{id}/password")]
    public async Task<ActionResult<ManagedUserDto>> ResetPassword(string id, [FromBody] ResetPasswordRequest request)
    {
        var user = await userManager.FindByIdAsync(id);
        if (user is null) return NotFound();

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var reset = await userManager.ResetPasswordAsync(user, token, request.Password ?? "");
        if (!reset.Succeeded) return BadRequest(new { message = Describe(reset) });

        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.ResetAccessFailedCountAsync(user);
        return Ok(await ToDto(user));
    }

    private async Task<int> ActiveAdminCount() =>
        (await userManager.GetUsersInRoleAsync("Admin")).Count(u => u.IsActive);

    private async Task<ManagedUserDto> ToDto(ApplicationUser user)
    {
        var roles = await userManager.GetRolesAsync(user);
        return new ManagedUserDto(
            Id: user.Id,
            Email: user.Email!,
            FullName: user.FullName,
            Role: roles.FirstOrDefault() ?? "Viewer",
            IsActive: user.IsActive,
            IsLockedOut: await userManager.IsLockedOutAsync(user),
            CreatedAt: user.CreatedAt);
    }

    private static string Describe(IdentityResult result) =>
        string.Join(" ", result.Errors.Select(e => e.Description));
}
