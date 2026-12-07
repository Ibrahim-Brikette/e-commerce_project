using e_commerce.Models.DTOs.Auth;

namespace e_commerce.Infrastructure;

// Readable names for the permission claims ("Permissions.Products.ManageStock" -> "Products" / "Change stock"),
// used by the /Manage roles and users pages. The claim values themselves never change.
public static class PermissionText
{
    private static readonly Dictionary<string, (string Label, string Help)> Texts = new()
    {
        [Permissions.Products.Create] = ("Create products", "Add new products (with their variants and photos)."),
        [Permissions.Products.Edit] = ("Edit products", "Change details, prices, variants and photos; show or hide."),
        [Permissions.Products.Delete] = ("Delete products", "Remove products that were never ordered."),
        [Permissions.Products.ManageStock] = ("Change stock", "Set the stock of each variant."),
        [Permissions.Products.ViewInactive] = ("See hidden products", "Open hidden products in the shop (preview)."),
        [Permissions.Categories.Manage] = ("Manage categories", "Create, rename and delete categories."),
        [Permissions.Brands.Manage] = ("Manage brands", "Create, rename and delete brands."),
        [Permissions.Orders.ViewAll] = ("See all orders", "Open every customer's orders (/Manage/Orders)."),
        [Permissions.Orders.UpdateStatus] = ("Change order status", "Confirm, ship, deliver or cancel orders."),
        [Permissions.Orders.UpdatePayment] = ("Change payment status", "Mark cash orders paid; mark payments refunded or failed."),
        [Permissions.Users.View] = ("See users", "Open the user list and user pages."),
        [Permissions.Users.Create] = ("Create users", "Reserved for later use."),
        [Permissions.Users.Edit] = ("Edit users", "Reserved for later use."),
        [Permissions.Users.Delete] = ("Delete users", "Reserved for later use."),
        [Permissions.Users.Unlock] = ("Unlock users", "Reserved for later use (unlocking uses Manage users)."),
        [Permissions.Users.Manage] = ("Manage users", "Create staff accounts, ban, unban and unlock users."),
        [Permissions.Roles.Manage] = ("Manage roles", "Change what each role can do, and give roles or permissions to users."),
        [Permissions.Reports.View] = ("See reports", "Revenue, sales charts and the CSV export (/Manage/Reports), and the money cards of the dashboard.")
    };

    // "Permissions.Products.ManageStock" -> "Products"
    public static string Group(string permission)
    {
        var parts = permission.Split('.');
        return parts.Length >= 3 ? parts[1] : "Other";
    }

    public static string Label(string permission) =>
        Texts.TryGetValue(permission, out var t) ? t.Label : permission.Split('.').Last();

    public static string Help(string permission) =>
        Texts.TryGetValue(permission, out var t) ? t.Help : string.Empty;

    // All permissions, grouped and in a stable order: Orders, Products, Categories, Brands, Users, Roles
    public static IEnumerable<IGrouping<string, string>> Grouped()
    {
        string[] order = { "Orders", "Reports", "Products", "Categories", "Brands", "Users", "Roles" };
        return Permissions.GetAll()
            .GroupBy(Group)
            .OrderBy(g => Array.IndexOf(order, g.Key) is var i && i < 0 ? 99 : i);
    }
}
