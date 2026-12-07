namespace e_commerce.Models.DTOs.Auth
{
    public static class Permissions
    {
        public const string ClaimType = "Permission";

        public static class Users
        {
            public const string View = "Permissions.Users.View";
            public const string Create = "Permissions.Users.Create";
            public const string Edit = "Permissions.Users.Edit";
            public const string Delete = "Permissions.Users.Delete";
            public const string Unlock = "Permissions.Users.Unlock";
            public const string Manage = "Permissions.Users.Manage";
        }

        // Assigning roles and permissions (api/admin/roles, api/admin/users/{id}/roles|permissions)
        public static class Roles
        {
            public const string Manage = "Permissions.Roles.Manage";
        }

        // Catalog: products, their variants, details, images and stock
        public static class Products
        {
            public const string Create = "Permissions.Products.Create";
            public const string Edit = "Permissions.Products.Edit";
            public const string Delete = "Permissions.Products.Delete";
            public const string ManageStock = "Permissions.Products.ManageStock";
            public const string ViewInactive = "Permissions.Products.ViewInactive";
        }

        public static class Brands
        {
            public const string Manage = "Permissions.Brands.Manage";
        }

        public static class Categories
        {
            public const string Manage = "Permissions.Categories.Manage";
        }

        // Customers always see and cancel their own orders; these are for staff
        public static class Orders
        {
            public const string ViewAll = "Permissions.Orders.ViewAll";
            public const string UpdateStatus = "Permissions.Orders.UpdateStatus";
            public const string UpdatePayment = "Permissions.Orders.UpdatePayment";
        }

        // Money figures: /Manage/Reports, the revenue cards of the dashboard, /api/admin/reports
        public static class Reports
        {
            public const string View = "Permissions.Reports.View";
        }

        public static IEnumerable<string> GetAll() =>
            typeof(Permissions)
                .GetNestedTypes()
                .SelectMany(t => t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                .Where(f => f.IsLiteral && f.FieldType == typeof(string))
                .Select(f => (string)f.GetRawConstantValue()!);
    }
}
