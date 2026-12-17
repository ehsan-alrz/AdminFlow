namespace AdminFlow.Application.Users;

public interface IUserService
{
    Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default);

    Task<UserResult<UserSummaryDto>> CreateAsync(
        CreateUserRequest request, CancellationToken ct = default);

    Task<UserResult<UserSummaryDto>> UpdateAsync(
        Guid id, UpdateUserRequest request, CancellationToken ct = default);

    Task<UserResult<UserSummaryDto>> SetActiveAsync(
        Guid id, bool isActive, Guid requesterId, CancellationToken ct = default);
}
