using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Entities;
using WikiTerra.Data;
using WikiTerra.Data.Services;

namespace WikiTerra.Tests.Unit;

public sealed class UserServiceTests
{
    [Fact]
    public async Task Register_CreatesUserAndHashesPassword()
    {
        var factory = new TestDbContextFactory();
        var service = new UserService(factory);

        var result = await service.RegisterAsync("  Roque@Example.COM ", " Roque ", "contraseña-larga");

        Assert.True(result.Success);
        Assert.NotNull(result.User);
        Assert.Equal("roque@example.com", result.User.Email);
        Assert.Equal("Roque", result.User.DisplayName);

        await using var db = factory.CreateDbContext();
        var stored = await db.AppUsers.SingleAsync();
        Assert.NotEqual("contraseña-larga", stored.PasswordHash);
        Assert.NotEmpty(stored.PasswordHash);
    }

    [Fact]
    public async Task VerifyCredentials_AcceptsCorrectPasswordAndRejectsWrongOne()
    {
        var factory = new TestDbContextFactory();
        var service = new UserService(factory);
        await service.RegisterAsync("roque@example.com", "Roque", "contraseña-larga");

        var valid = await service.VerifyCredentialsAsync("ROQUE@example.com", "contraseña-larga");
        var invalid = await service.VerifyCredentialsAsync("roque@example.com", "otra-cosa");

        Assert.NotNull(valid);
        Assert.Equal("Roque", valid.DisplayName);
        Assert.Null(invalid);
    }

    [Fact]
    public async Task Register_RejectsDuplicateEmailIgnoringCase()
    {
        var factory = new TestDbContextFactory();
        var service = new UserService(factory);
        await service.RegisterAsync("roque@example.com", "Roque", "contraseña-larga");

        var duplicate = await service.RegisterAsync("ROQUE@example.com", "Otro", "otra-contraseña");

        Assert.False(duplicate.Success);
        Assert.Equal("exists", duplicate.Error);
    }

    [Fact]
    public async Task Register_RejectsShortPasswordAndInvalidEmail()
    {
        var factory = new TestDbContextFactory();
        var service = new UserService(factory);

        var shortPassword = await service.RegisterAsync("roque@example.com", "Roque", "corta");
        var invalidEmail = await service.RegisterAsync("no-es-email", "Roque", "contraseña-larga");

        Assert.Equal("invalid", shortPassword.Error);
        Assert.Equal("invalid", invalidEmail.Error);
    }

    [Fact]
    public async Task Merge_MovesAnonymousEntriesAndRemovesSourceBoard()
    {
        var factory = new TestDbContextFactory();
        await SeedBoardsAsync(factory);
        var progress = new ProgressService(factory);

        var merged = await progress.MergeAsync("anon-token", "user:7");

        Assert.Equal("user:7", merged.Token);
        var entry = Assert.Single(merged.Entries);
        Assert.Equal("eye-of-cthulhu", entry.BossSlug);
        Assert.True(entry.Defeated);
        Assert.Equal(2, entry.Deaths);

        await using var db = factory.CreateDbContext();
        Assert.Null(await db.ProgressBoards.FirstOrDefaultAsync(b => b.Token == "anon-token"));
        var target = await db.ProgressBoards.SingleAsync(b => b.Token == "user:7");
        Assert.Equal(7, target.UserId);
    }

    [Fact]
    public async Task Merge_KeepsTargetValuesAndFillsMissingOnConflict()
    {
        var factory = new TestDbContextFactory();
        await SeedBoardsAsync(factory, targetDeaths: 5, targetNotes: null);
        var progress = new ProgressService(factory);

        var merged = await progress.MergeAsync("anon-token", "user:7");

        var entry = Assert.Single(merged.Entries);
        Assert.True(entry.Defeated);
        Assert.Equal(5, entry.Deaths);
        Assert.Equal("nota anónima", entry.Notes);
    }

    private static async Task SeedBoardsAsync(
        TestDbContextFactory factory, int? targetDeaths = null, string? targetNotes = null)
    {
        await using var db = factory.CreateDbContext();
        db.ProgressBoards.Add(new ProgressBoard
        {
            Token = "anon-token",
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
            Entries =
            {
                new ProgressEntry
                {
                    BossSlug = "eye-of-cthulhu",
                    Defeated = true,
                    Deaths = 2,
                    Notes = "nota anónima",
                    UpdatedAtUtc = DateTime.UtcNow
                }
            }
        });

        db.ProgressBoards.Add(new ProgressBoard
        {
            Token = "user:7",
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow,
            Entries =
            {
                new ProgressEntry
                {
                    BossSlug = "eye-of-cthulhu",
                    Defeated = false,
                    Deaths = targetDeaths,
                    Notes = targetNotes,
                    UpdatedAtUtc = DateTime.UtcNow
                }
            }
        });

        await db.SaveChangesAsync();
    }

    private sealed class TestDbContextFactory : IDbContextFactory<WikiTerraDbContext>
    {
        private readonly DbContextOptions<WikiTerraDbContext> _options =
            new DbContextOptionsBuilder<WikiTerraDbContext>()
                .UseInMemoryDatabase("users-" + Guid.NewGuid())
                .Options;

        public WikiTerraDbContext CreateDbContext() => new(_options);

        public Task<WikiTerraDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }
}
