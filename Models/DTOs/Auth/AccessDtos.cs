using System.ComponentModel.DataAnnotations;

namespace e_commerce.DTOs.Auth;

// Body of POST /api/admin/users/{userId}/roles
public record AssignRoleDto([Required] string Role);

// Body of POST /api/admin/users/{userId}/permissions
public record AssignPermissionDto([Required] string Permission);

// Body of POST /api/admin/roles
public record CreateRoleDto([Required] string Name);

// Body of PUT /api/admin/roles/{roleName}/permissions (replaces the role's whole list)
public record SetRolePermissionsDto([Required] List<string> Permissions);

// A role and the permissions it grants
public record RoleAccessDto(string Name, IReadOnlyList<string> Permissions);

// What a user can do: roles, permissions given to them directly, and everything combined
public record UserAccessDto(
    Guid UserId,
    string? Email,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> DirectPermissions,
    IReadOnlyList<string> EffectivePermissions);
