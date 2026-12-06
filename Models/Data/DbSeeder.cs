using System.Security.Claims;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace e_commerce.Models.Data;

// Runs at startup. Safe to run every time: it only creates what is missing.
//   - Roles: Admin, Customer
//   - Admin role gets every permission from Permissions.cs as a role claim (AspNetRoleClaims),
//     which TokenService reads to put the permissions in the JWT
//   - Every product has at least one variant: products without one get a "Default" variant (stock 0)
//   - First admin account, read from configuration (use dotnet user-secrets, never appsettings.json):
//       dotnet user-secrets set "SeedAdmin:Email" "admin@example.com"
//       dotnet user-secrets set "SeedAdmin:Password" "A-Strong-Password-123!"
public static class DbSeeder
{
    public const string AdminRole = "Admin";
    public const string CustomerRole = "Customer";

    public static async Task SeedAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<Role>>();
        var userManager = services.GetRequiredService<UserManager<User>>();
        var config = services.GetRequiredService<IConfiguration>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder");

        // 1. Roles
        foreach (var roleName in new[] { AdminRole, CustomerRole })
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                var result = await roleManager.CreateAsync(new Role { Name = roleName });
                ThrowIfFailed(result, $"create role '{roleName}'");
                logger.LogInformation("Created role {Role}", roleName);
            }
        }

        var adminRole = (await roleManager.FindByNameAsync(AdminRole))!;

        // 2. Admin role claims (AspNetRoleClaims). New permissions added to Permissions.cs are picked up on next start
        var allPermissionNames = Permissions.GetAll().ToList();

        var existingClaims = (await roleManager.GetClaimsAsync(adminRole))
            .Where(c => c.Type == Permissions.ClaimType)
            .Select(c => c.Value)
            .ToHashSet();
            
        foreach (var permission in allPermissionNames.Where(p => !existingClaims.Contains(p)))
        {
            var result = await roleManager.AddClaimAsync(adminRole, new Claim(Permissions.ClaimType, permission));
            ThrowIfFailed(result, $"add permission '{permission}' to Admin");
        }

        // 3. Every product needs at least one variant (stock, cart and order lines live on variants)
        var db = services.GetRequiredService<AppDbContext>();
        var productsWithoutVariant = await db.Products
            .Where(p => !p.Variants.Any())
            .Select(p => p.Id)
            .ToListAsync();
        if (productsWithoutVariant.Count > 0)
        {
            foreach (var productId in productsWithoutVariant)
                db.ProductVariants.Add(new ProductVariant
                {
                    ProductId = productId,
                    Description = ProductVariant.DefaultDescription,
                    Stock = 0
                });
            await db.SaveChangesAsync();
            logger.LogInformation("Created a Default variant for {Count} product(s)", productsWithoutVariant.Count);
        }

        // 4. First admin user
        var adminEmail = config["SeedAdmin:Email"];
        var adminPassword = config["SeedAdmin:Password"];
        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
        {
            logger.LogWarning("SeedAdmin:Email / SeedAdmin:Password are not set, so no admin user was created. " +
                              "Set them with dotnet user-secrets and restart the app.");
            return;
        }

        var admin = await userManager.FindByEmailAsync(adminEmail);
        if (admin is null)
        {
            admin = new User
            {
                UserName = adminEmail,
                Email = adminEmail,
                FirstName = "Admin",
                LastName = "User",
                FullName = "Admin User",
                EmailConfirmed = true // seeded admin does not need email verification
            };

            var createResult = await userManager.CreateAsync(admin, adminPassword);
            ThrowIfFailed(createResult, $"create admin user '{adminEmail}'");
            logger.LogInformation("Created admin user {Email}", adminEmail);
        }

        if (!await userManager.IsInRoleAsync(admin, AdminRole))
        {
            var roleResult = await userManager.AddToRoleAsync(admin, AdminRole);
            ThrowIfFailed(roleResult, $"add '{adminEmail}' to Admin role");
        }
    }

    private static void ThrowIfFailed(IdentityResult result, string action)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Seeding failed to {action}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
