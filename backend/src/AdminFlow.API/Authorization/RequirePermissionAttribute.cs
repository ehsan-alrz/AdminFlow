using Microsoft.AspNetCore.Authorization;

namespace AdminFlow.API.Authorization;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public RequirePermissionAttribute(string permission)
    {
        Permission = permission;
        Policy = PermissionPolicyProvider.Prefix + permission;
    }

    public string Permission { get; }
}
