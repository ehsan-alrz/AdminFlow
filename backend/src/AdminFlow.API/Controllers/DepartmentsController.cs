using System.Security.Claims;
using AdminFlow.Application.Auditing;
using AdminFlow.Application.Auth;
using AdminFlow.Application.Departments;
using AdminFlow.Domain.Authorization;
using AdminFlow.API.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminFlow.API.Controllers;

[ApiController]
[Route("api/departments")]
[Authorize]
public class DepartmentsController(
    IDepartmentService departmentService,
    IAuthService authService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct) =>
        Ok(await departmentService.GetAllAsync(ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var result = await departmentService.GetByIdAsync(id, ct);
        return ToResponse(result);
    }

    [HttpPost]
    [RequirePermission(Permissions.DepartmentsManage)]
    public async Task<IActionResult> Create(CreateDepartmentRequest request, CancellationToken ct)
    {
        var actor = await ResolveActorAsync(ct);
        if (actor is null)
        {
            return Unauthorized();
        }

        var result = await departmentService.CreateAsync(request, actor, ct);
        return result.Succeeded
            ? CreatedAtAction(nameof(GetById), new { id = result.Value!.Id }, result.Value)
            : ToResponse(result);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.DepartmentsManage)]
    public async Task<IActionResult> Update(Guid id, UpdateDepartmentRequest request, CancellationToken ct)
    {
        var actor = await ResolveActorAsync(ct);
        if (actor is null)
        {
            return Unauthorized();
        }

        var result = await departmentService.UpdateAsync(id, request, actor, ct);
        return ToResponse(result);
    }

    [HttpPost("{id:guid}/activate")]
    [RequirePermission(Permissions.DepartmentsManage)]
    public Task<IActionResult> Activate(Guid id, CancellationToken ct) =>
        SetActive(id, isActive: true, ct);

    [HttpPost("{id:guid}/deactivate")]
    [RequirePermission(Permissions.DepartmentsManage)]
    public Task<IActionResult> Deactivate(Guid id, CancellationToken ct) =>
        SetActive(id, isActive: false, ct);

    private async Task<IActionResult> SetActive(Guid id, bool isActive, CancellationToken ct)
    {
        var actor = await ResolveActorAsync(ct);
        if (actor is null)
        {
            return Unauthorized();
        }

        var result = await departmentService.SetActiveAsync(id, isActive, actor, ct);
        return ToResponse(result);
    }

    private async Task<AuditActor?> ResolveActorAsync(CancellationToken ct)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(claim, out var userId))
        {
            return null;
        }

        var user = await authService.GetCurrentUserAsync(userId, ct);
        return user is null ? null : new AuditActor(user.Id, user.Email);
    }

    private IActionResult ToResponse(DepartmentResult<DepartmentDto> result) =>
        result.Error switch
        {
            DepartmentError.None => Ok(result.Value),
            DepartmentError.NotFound => NotFound(new { message = FirstMessage(result) }),
            DepartmentError.DuplicateCode => Conflict(new { message = FirstMessage(result) }),
            _ => BadRequest(new { message = FirstMessage(result) })
        };

    private static string FirstMessage(DepartmentResult<DepartmentDto> result) =>
        result.Messages.FirstOrDefault() ?? "The request could not be processed.";
}
