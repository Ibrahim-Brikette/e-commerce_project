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

        // Add or keep your other modules (Products, Orders, etc.) here...

        public static IEnumerable<string> GetAll() =>
            typeof(Permissions)
                .GetNestedTypes()
                .SelectMany(t => t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                .Where(f => f.IsLiteral && f.FieldType == typeof(string))
                .Select(f => (string)f.GetRawConstantValue()!);
    }
}
