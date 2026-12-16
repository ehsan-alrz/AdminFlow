namespace AdminFlow.Application.Users;

public interface IUserRepository
{
    Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default);

    Task<bool> EmailExistsAsync(string email, CancellationToken ct = default);

    Task<UserCreateOutcome> CreateAsync(
        string email,
        string fullName,
        string password,
        string role,
        Guid? departmentId,
        CancellationToken ct = default);
}
