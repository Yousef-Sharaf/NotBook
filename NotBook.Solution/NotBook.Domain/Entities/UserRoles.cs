namespace NotBook.Domain.Entities
{
    public static class UserRoles
    {
        public const string User = "User";
        public const string Admin = "Admin";

        public static readonly IReadOnlyList<string> All = [User, Admin];
    }
}
