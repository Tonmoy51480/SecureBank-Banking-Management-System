namespace SecureBank.Web.Authorization;

public static class AppPolicies
{
    public const string AdminOnly = "AdminOnly";
    public const string EmployeeOrAdmin = "EmployeeOrAdmin";
    public const string CustomerOnly = "CustomerOnly";
}
