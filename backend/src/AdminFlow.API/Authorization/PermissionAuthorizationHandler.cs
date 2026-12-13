using System.Security.Claims;
using AdminFlow.Domain.Authorization;
using Microsoft.AspNetCore.Authorization;

namespace AdminFlow.API.Authorization;

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var roles = context.User
            .FindAll(ClaimTypes.Role)
            .Select(claim => claim.Value);

        if (RolePolicy.HasPermission(roles, requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
