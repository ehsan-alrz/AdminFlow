using Microsoft.AspNetCore.Authorization;

namespace AdminFlow.API.Authorization;

public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;
