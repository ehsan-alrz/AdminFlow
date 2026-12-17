namespace AdminFlow.Application.Users;

public interface IUserRepository
{
    Task<IReadOnlyList<UserSummaryDto>> ListAsync(CancellationToken ct = default);

    Task<UserSummaryDto?> FindAsync(Guid id, CancellationToken ct = default);

    Task<bool> EmailExistsAsync(string email, CancellationToken ct = default);

    Task<UserCreateOutcome> CreateAsync(
        string email,
        string fullName,
        string password,
        string role,
        Guid? departmentId,
        CancellationToken ct = default);

    Task<UserUpdateOutcome> UpdateAsync(
        Guid id,
        string fullName,
        string role,
        Guid? departmentId,
        CancellationToken ct = default);

    Task<UserUpdateOutcome> SetActiveAsync(
        Guid id, bool isActive, CancellationToken ct = default);
}
