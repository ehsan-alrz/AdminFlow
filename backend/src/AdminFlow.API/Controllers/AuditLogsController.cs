using AdminFlow.API.Authorization;
using AdminFlow.Application.Auditing;
using AdminFlow.Domain.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

[ApiController]
[Route("api/audit-logs")]
[Authorize]
public class AuditLogsController(IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.AuditLogsRead)]
    public async Task<IActionResult> GetAll(CancellationToken ct) =>
        Ok(await auditLogService.ListAsync(ct));
}
