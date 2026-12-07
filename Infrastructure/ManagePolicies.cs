using e_commerce.Models.DTOs.Auth;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace e_commerce.Infrastructure;

// Access rules of the /Manage pages. They are NOT tied to a role: a user gets in when one of their
// roles (or the user directly) has the needed permission claim. Each policy means "at least one of".
public static class ManagePolicies
{
    // Any management page: the "Manage" link in the header and /Manage itself
    public const string Any = "Manage.Any";
    // The product list
    public const string Products = "Manage.Products";
    // The product edit page: edit the product, or only its stock
    public const string ProductEditOrStock = "Manage.ProductEditOrStock";
    // The orders pages: seeing every customer's orders
    public const string Orders = "Manage.Orders";
    // The users pages: any user permission
    public const string Users = "Manage.Users";
    // Roles and permissions
    public const string Roles = "Manage.Roles";
    // Reports (money figures)
    public const string Reports = "Manage.Reports";

    public static readonly string[] ProductPermissions =
    {
        Permissions.Products.Create, Permissions.Products.Edit, Permissions.Products.Delete,
        Permissions.Products.ManageStock, Permissions.Products.ViewInactive
    };

    public static readonly string[] OrderPermissions =
    {
        Permissions.Orders.ViewAll, Permissions.Orders.UpdateStatus, Permissions.Orders.UpdatePayment
    };

    public static readonly string[] UserPermissions =
    {
        Permissions.Users.View, Permissions.Users.Create, Permissions.Users.Edit, Permissions.Users.Delete,
        Permissions.Users.Unlock, Permissions.Users.Manage
    };

    public static readonly string[] AllManagePermissions =
        ProductPermissions
            .Concat(new[] { Permissions.Brands.Manage, Permissions.Categories.Manage, Permissions.Roles.Manage, Permissions.Reports.View })
            .Concat(OrderPermissions)
            .Concat(UserPermissions)
            .ToArray();

    public static void Register(AuthorizationOptions options)
    {
        options.AddPolicy(Any, p => p.RequireAssertion(c => HasAny(c.User, AllManagePermissions)));
        options.AddPolicy(Products, p => p.RequireAssertion(c => HasAny(c.User, ProductPermissions)));
        options.AddPolicy(ProductEditOrStock, p => p.RequireAssertion(c =>
            HasAny(c.User, Permissions.Products.Edit, Permissions.Products.ManageStock)));
        // Orders pages need ViewAll, like GET /api/orders?scope=all; changing them needs UpdateStatus / UpdatePayment
        options.AddPolicy(Orders, p => p.RequireAssertion(c => HasAny(c.User, Permissions.Orders.ViewAll)));
        options.AddPolicy(Users, p => p.RequireAssertion(c => HasAny(c.User, UserPermissions)));
        options.AddPolicy(Roles, p => p.RequireAssertion(c => HasAny(c.User, Permissions.Roles.Manage)));
        options.AddPolicy(Reports, p => p.RequireAssertion(c => HasAny(c.User, Permissions.Reports.View)));
    }

    public static bool HasAny(ClaimsPrincipal user, params string[] permissions) =>
        user.Claims.Any(c => c.Type == Permissions.ClaimType && permissions.Contains(c.Value));
}
