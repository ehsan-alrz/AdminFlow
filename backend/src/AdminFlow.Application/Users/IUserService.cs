namespace AdminFlow.Application.Users;

public interface IUserService
{
    Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default);

    Task<UserResult<UserSummaryDto>> CreateAsync(
        CreateUserRequest request, CancellationToken ct = default);
}
