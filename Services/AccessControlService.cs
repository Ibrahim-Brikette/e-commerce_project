using System.Security.Claims;
using e_commerce.DTOs.Auth;
using e_commerce.Models.Data;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using Microsoft.AspNetCore.Identity;

namespace e_commerce.Services.Auth;

// Admin management of roles and permissions. Everything is stored in Identity's own tables:
//   user <-> role         : AspNetUserRoles   (userManager.AddToRoleAsync / RemoveFromRoleAsync)
//   role <-> permission   : AspNetRoleClaims  (roleManager.AddClaimAsync / RemoveClaimAsync)
//   user <-> permission   : AspNetUserClaims  (userManager.AddClaimAsync / RemoveClaimAsync)
// A permission is a claim of type Permissions.ClaimType ("Permission") whose value is a constant from Permissions.cs.
// Changes reach a user's token at their next login or refresh (within 15 minutes).
public interface IAccessControlService
{
    IReadOnlyList<string> GetAllPermissions();
    Task<IReadOnlyList<RoleAccessDto>> GetRolesAsync();
    Task<ServiceResult> SetRolePermissionsAsync(string roleName, IEnumerable<string> permissions);
    Task<ServiceResult> CreateRoleAsync(string roleName);
    Task<ServiceResult> DeleteRoleAsync(string roleName);

    Task<ServiceResult<UserAccessDto>> GetUserAccessAsync(Guid userId);
    Task<ServiceResult> AssignRoleAsync(Guid userId, string roleName);
    Task<ServiceResult> RemoveRoleAsync(Guid userId, string roleName, Guid currentAdminId);
    Task<ServiceResult> AssignPermissionAsync(Guid userId, string permission);
    Task<ServiceResult> RemovePermissionAsync(Guid userId, string permission);
}

public class AccessControlService : IAccessControlService
{
    private readonly UserManager<User> _userManager;
    private readonly RoleManager<Role> _roleManager;

    public AccessControlService(UserManager<User> userManager, RoleManager<Role> roleManager)
    {
        _userManager = userManager;
        _roleManager = roleManager;
    }

    public IReadOnlyList<string> GetAllPermissions() => Permissions.GetAll().OrderBy(p => p).ToList();

    // ROLES -> PERMISSIONS (AspNetRoleClaims)

    public async Task<IReadOnlyList<RoleAccessDto>> GetRolesAsync()
    {
        var result = new List<RoleAccessDto>();
        foreach (var role in _roleManager.Roles.OrderBy(r => r.Name).ToList())
        {
            var permissions = (await _roleManager.GetClaimsAsync(role))
                .Where(c => c.Type == Permissions.ClaimType)
                .Select(c => c.Value)
                .OrderBy(p => p)
                .ToList();
            result.Add(new RoleAccessDto(role.Name!, permissions));
        }
        return result;
    }

    // Replaces the role's permissions with exactly the given list: adds the missing ones, removes the others
    public async Task<ServiceResult> SetRolePermissionsAsync(string roleName, IEnumerable<string> permissions)
    {
        var role = await _roleManager.FindByNameAsync(roleName);
        if (role is null)
            return ServiceResult.Fail(404, $"Role '{roleName}' not found.");

        // Admin always has every permission (the seeder re-adds them at startup), so editing it here would be undone
        if (role.Name == DbSeeder.AdminRole)
            return ServiceResult.Fail(400, "The Admin role always has every permission and cannot be edited.");

        var wanted = permissions.Distinct().ToList();
        var unknown = wanted.Except(Permissions.GetAll()).ToList();
        if (unknown.Count > 0)
            return ServiceResult.Fail(400, "Unknown permission(s).", unknown);

        var currentClaims = (await _roleManager.GetClaimsAsync(role))
            .Where(c => c.Type == Permissions.ClaimType)
            .ToList();

        foreach (var claim in currentClaims.Where(c => !wanted.Contains(c.Value)))
        {
            var removed = await _roleManager.RemoveClaimAsync(role, claim);
            if (!removed.Succeeded)
                return ServiceResult.Fail(500, $"Could not remove '{claim.Value}'.", removed.Errors.Select(e => e.Description));
        }

        var currentValues = currentClaims.Select(c => c.Value).ToHashSet();
        foreach (var permission in wanted.Where(p => !currentValues.Contains(p)))
        {
            var added = await _roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, permission));
            if (!added.Succeeded)
                return ServiceResult.Fail(500, $"Could not add '{permission}'.", added.Errors.Select(e => e.Description));
        }

        return ServiceResult.Ok($"Permissions of role '{role.Name}' updated.");
    }

    // A new role starts with no permission. Names: letters, digits, spaces and - (2 to 30 characters).
    public async Task<ServiceResult> CreateRoleAsync(string roleName)
    {
        var name = (roleName ?? string.Empty).Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[A-Za-z][A-Za-z0-9 \-]{1,29}$"))
            return ServiceResult.Fail(400, "A role name is 2 to 30 letters, digits, spaces or -, starting with a letter.");
        if (await _roleManager.RoleExistsAsync(name))
            return ServiceResult.Fail(409, $"The role '{name}' already exists.");

        var result = await _roleManager.CreateAsync(new Role { Name = name });
        if (!result.Succeeded)
            return ServiceResult.Fail(400, "Could not create the role.", result.Errors.Select(e => e.Description));
        return ServiceResult.Ok($"Role '{name}' created. Now choose its permissions.");
    }

    // Admin and Customer are built in. A role still given to someone cannot be deleted.
    public async Task<ServiceResult> DeleteRoleAsync(string roleName)
    {
        var role = await _roleManager.FindByNameAsync(roleName);
        if (role is null)
            return ServiceResult.Fail(404, $"Role '{roleName}' not found.");
        if (role.Name is DbSeeder.AdminRole or DbSeeder.CustomerRole)
            return ServiceResult.Fail(400, $"The {role.Name} role is built in and cannot be deleted.");

        var holders = await _userManager.GetUsersInRoleAsync(role.Name!);
        if (holders.Count > 0)
            return ServiceResult.Fail(409, $"{holders.Count} user(s) still have the role '{role.Name}'. Remove it from them first.");

        var result = await _roleManager.DeleteAsync(role);
        if (!result.Succeeded)
            return ServiceResult.Fail(400, "Could not delete the role.", result.Errors.Select(e => e.Description));
        return ServiceResult.Ok($"Role '{role.Name}' deleted.");
    }

    // USERS -> ROLES (AspNetUserRoles) and USERS -> PERMISSIONS (AspNetUserClaims)

    public async Task<ServiceResult<UserAccessDto>> GetUserAccessAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ServiceResult<UserAccessDto>.Fail(404, "User not found.");

        var roles = (await _userManager.GetRolesAsync(user)).OrderBy(r => r).ToList();

        var direct = (await _userManager.GetClaimsAsync(user))
            .Where(c => c.Type == Permissions.ClaimType)
            .Select(c => c.Value)
            .ToList();

        // Effective = everything the user's roles grant + their direct permissions (same rule as TokenService)
        var effective = new HashSet<string>(direct);
        foreach (var roleName in roles)
        {
            var role = await _roleManager.FindByNameAsync(roleName);
            if (role is null) continue;
            foreach (var claim in await _roleManager.GetClaimsAsync(role))
                if (claim.Type == Permissions.ClaimType)
                    effective.Add(claim.Value);
        }

        return ServiceResult<UserAccessDto>.Ok(new UserAccessDto(
            user.Id, user.Email, roles, direct.OrderBy(p => p).ToList(), effective.OrderBy(p => p).ToList()));
    }

    public async Task<ServiceResult> AssignRoleAsync(Guid userId, string roleName)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ServiceResult.Fail(404, "User not found.");

        if (!await _roleManager.RoleExistsAsync(roleName))
            return ServiceResult.Fail(400, $"Role '{roleName}' does not exist.");

        if (await _userManager.IsInRoleAsync(user, roleName))
            return ServiceResult.Ok($"User already has the role '{roleName}'.");

        var result = await _userManager.AddToRoleAsync(user, roleName);
        if (!result.Succeeded)
            return ServiceResult.Fail(400, "Could not assign the role.", result.Errors.Select(e => e.Description));

        return ServiceResult.Ok($"Role '{roleName}' assigned.");
    }

    public async Task<ServiceResult> RemoveRoleAsync(Guid userId, string roleName, Guid currentAdminId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ServiceResult.Fail(404, "User not found.");

        if (!await _userManager.IsInRoleAsync(user, roleName))
            return ServiceResult.Fail(404, $"User does not have the role '{roleName}'.");

        // Never lock everyone out of administration
        if (string.Equals(roleName, DbSeeder.AdminRole, StringComparison.OrdinalIgnoreCase))
        {
            if (userId == currentAdminId)
                return ServiceResult.Fail(400, "You cannot remove the Admin role from yourself.");

            var admins = await _userManager.GetUsersInRoleAsync(DbSeeder.AdminRole);
            if (admins.Count <= 1)
                return ServiceResult.Fail(400, "This is the last admin. Give another user the Admin role first.");
        }

        var result = await _userManager.RemoveFromRoleAsync(user, roleName);
        if (!result.Succeeded)
            return ServiceResult.Fail(400, "Could not remove the role.", result.Errors.Select(e => e.Description));

        return ServiceResult.Ok($"Role '{roleName}' removed.");
    }

    public async Task<ServiceResult> AssignPermissionAsync(Guid userId, string permission)
    {
        if (!Permissions.GetAll().Contains(permission))
            return ServiceResult.Fail(400, $"Unknown permission '{permission}'.");

        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ServiceResult.Fail(404, "User not found.");

        var existing = await _userManager.GetClaimsAsync(user);
        if (existing.Any(c => c.Type == Permissions.ClaimType && c.Value == permission))
            return ServiceResult.Ok("User already has this permission.");

        var result = await _userManager.AddClaimAsync(user, new Claim(Permissions.ClaimType, permission));
        if (!result.Succeeded)
            return ServiceResult.Fail(400, "Could not assign the permission.", result.Errors.Select(e => e.Description));

        return ServiceResult.Ok($"Permission '{permission}' assigned.");
    }

    // Removes a permission given directly to the user. A permission that comes from one of their roles stays.
    public async Task<ServiceResult> RemovePermissionAsync(Guid userId, string permission)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return ServiceResult.Fail(404, "User not found.");

        var claim = (await _userManager.GetClaimsAsync(user))
            .FirstOrDefault(c => c.Type == Permissions.ClaimType && c.Value == permission);
        if (claim is null)
            return ServiceResult.Fail(404, "The user does not have this permission directly (it may come from a role).");

        var result = await _userManager.RemoveClaimAsync(user, claim);
        if (!result.Succeeded)
            return ServiceResult.Fail(400, "Could not remove the permission.", result.Errors.Select(e => e.Description));

        return ServiceResult.Ok($"Permission '{permission}' removed.");
    }
}
