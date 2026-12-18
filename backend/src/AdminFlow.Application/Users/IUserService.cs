using AdminFlow.Application.Auditing;

namespace AdminFlow.Application.Users;

public interface IUserService
{
    Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default);

    Task<UserResult<UserSummaryDto>> CreateAsync(
        CreateUserRequest request, AuditActor actor, CancellationToken ct = default);

    Task<UserResult<UserSummaryDto>> UpdateAsync(
        Guid id, UpdateUserRequest request, AuditActor actor, CancellationToken ct = default);

    Task<UserResult<UserSummaryDto>> SetActiveAsync(
        Guid id, bool isActive, AuditActor actor, CancellationToken ct = default);
}
