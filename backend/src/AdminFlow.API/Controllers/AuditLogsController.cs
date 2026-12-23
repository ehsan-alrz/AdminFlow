using System.Globalization;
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
    public async Task<IActionResult> GetAll(
        [FromQuery] string? page,
        [FromQuery] string? pageSize,
        [FromQuery] string? action,
        [FromQuery] string? entityType,
        CancellationToken ct)
    {
        if (!TryParsePaging(page, defaultValue: 1, out var pageNumber, out var error) ||
            !TryParsePaging(pageSize, defaultValue: 25, out var size, out error))
        {
            return BadRequest(new { message = error });
        }

        var query = new AuditLogQuery(pageNumber, size, action, entityType);
        var result = await auditLogService.ListAsync(query, ct);

        return result.Succeeded
            ? Ok(result.Value)
            : BadRequest(new { message = FirstMessage(result) });
    }

    private static bool TryParsePaging(
        string? raw, int defaultValue, out int value, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = defaultValue;
            return true;
        }

        if (int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        value = defaultValue;
        error = "Paging values must be whole numbers.";
        return false;
    }

    private static string FirstMessage(AuditLogResult<AuditLogPageDto> result) =>
        result.Messages.FirstOrDefault() ?? "The request could not be processed.";
}
