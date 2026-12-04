namespace WikiTerra.Core.Abstractions;

public sealed record UserAccountDto(int Id, string Email, string DisplayName);

public sealed record AuthResultDto(bool Success, string? Error, UserAccountDto? User);

public interface IUserService
{
    Task<AuthResultDto> RegisterAsync(
        string email,
        string displayName,
        string password,
        CancellationToken ct = default);

    Task<UserAccountDto?> VerifyCredentialsAsync(
        string email,
        string password,
        CancellationToken ct = default);

    Task<UserAccountDto?> FindByEmailAsync(string email, CancellationToken ct = default);

    Task<UserAccountDto?> GetByIdAsync(int id, CancellationToken ct = default);
}
