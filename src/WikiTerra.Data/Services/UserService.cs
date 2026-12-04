using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Entities;

namespace WikiTerra.Data.Services;

public sealed class UserService(IDbContextFactory<WikiTerraDbContext> factory) : IUserService
{
    private static readonly PasswordHasher<AppUser> Hasher = new();

    public async Task<AuthResultDto> RegisterAsync(
        string email, string displayName, string password, CancellationToken ct = default)
    {
        var normalizedEmail = NormalizeEmail(email);
        var normalizedName = (displayName ?? "").Trim();

        if (!IsValidEmail(normalizedEmail) || password is null || password.Length < 8
            || normalizedName.Length is 0 or > 120)
        {
            return new AuthResultDto(false, "invalid", null);
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        if (await db.AppUsers.AnyAsync(u => u.Email == normalizedEmail, ct))
            return new AuthResultDto(false, "exists", null);

        var user = new AppUser
        {
            Email = normalizedEmail,
            DisplayName = normalizedName,
            CreatedAtUtc = DateTime.UtcNow
        };
        user.PasswordHash = Hasher.HashPassword(user, password);

        db.AppUsers.Add(user);
        await db.SaveChangesAsync(ct);

        return new AuthResultDto(true, null, Map(user));
    }

    public async Task<UserAccountDto?> VerifyCredentialsAsync(
        string email, string password, CancellationToken ct = default)
    {
        var normalizedEmail = NormalizeEmail(email);
        if (string.IsNullOrEmpty(normalizedEmail) || string.IsNullOrEmpty(password)) return null;

        await using var db = await factory.CreateDbContextAsync(ct);
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);
        if (user is null) return null;

        var result = Hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) return null;

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = Hasher.HashPassword(user, password);

        user.LastLoginAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return Map(user);
    }

    public async Task<UserAccountDto?> FindByEmailAsync(string email, CancellationToken ct = default)
    {
        var normalizedEmail = NormalizeEmail(email);
        if (string.IsNullOrEmpty(normalizedEmail)) return null;

        await using var db = await factory.CreateDbContextAsync(ct);
        var user = await db.AppUsers.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        return user is null ? null : Map(user);
    }

    public async Task<UserAccountDto?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var user = await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);

        return user is null ? null : Map(user);
    }

    private static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    private static bool IsValidEmail(string email) =>
        email.Length <= 256 && System.Net.Mail.MailAddress.TryCreate(email, out _);

    private static UserAccountDto Map(AppUser user) => new(user.Id, user.Email, user.DisplayName);
}
