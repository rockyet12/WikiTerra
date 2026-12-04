using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Domain;
using WikiTerra.Core.Entities;
using WikiTerra.Data;
using WikiTerra.Data.Services;

namespace WikiTerra.Tests.Unit;

public sealed class RewardServiceTests
{
    [Fact]
    public async Task Evaluate_MissingBoard_ReturnsEverythingLocked()
    {
        var factory = new TestDbContextFactory();
        var service = new AchievementService(factory);

        var summary = await service.EvaluateAsync("nadie");

        Assert.Equal(0, summary.Defeated);
        Assert.Equal(18, summary.Total);
        Assert.False(summary.Completed);
        Assert.Null(summary.Title);
        Assert.Null(summary.UpdatedAtUtc);
        Assert.Equal(7, summary.Achievements.Count);
        Assert.All(summary.Achievements, a => Assert.False(a.Unlocked));

        await using var db = factory.CreateDbContext();
        Assert.Equal(0, await db.ProgressBoards.CountAsync());
    }

    [Fact]
    public async Task Evaluate_FirstBoss_UnlocksFirstBlood()
    {
        var factory = await SeedAsync(("king-slime", true, null));
        var service = new AchievementService(factory);

        var summary = await service.EvaluateAsync("user:1");

        Assert.Equal(1, summary.Defeated);
        Assert.False(summary.Completed);
        Assert.Equal("Cazador de jefes", summary.Title);

        var firstBlood = Find(summary, "first-blood");
        Assert.True(firstBlood.Unlocked);
        Assert.Equal(1, firstBlood.Progress);
        Assert.Equal(1, firstBlood.Target);
    }

    [Fact]
    public async Task Evaluate_PreHardmodeSet_DoesNotUnlockHardmode()
    {
        var factory = await SeedAsync(Progression.Slugs.Take(8).Select(s => (s, true, (int?)null)).ToArray());
        var service = new AchievementService(factory);

        var summary = await service.EvaluateAsync("user:1");

        Assert.True(Find(summary, "pre-hardmode").Unlocked);
        Assert.False(Find(summary, "hardmode").Unlocked);
        Assert.False(Find(summary, "halfway").Unlocked);
        Assert.False(Find(summary, "completionist").Unlocked);
        Assert.Equal("Veterano Pre-Modo Difícil", summary.Title);
    }

    [Fact]
    public async Task Evaluate_NineBosses_UnlocksHalfway()
    {
        var factory = await SeedAsync(Progression.Slugs.Take(9).Select(s => (s, true, (int?)null)).ToArray());
        var service = new AchievementService(factory);

        var summary = await service.EvaluateAsync("user:1");

        var halfway = Find(summary, "halfway");
        Assert.True(halfway.Unlocked);
        Assert.Equal(9, halfway.Progress);
        Assert.False(Find(summary, "completionist").Unlocked);
    }

    [Fact]
    public async Task Evaluate_AllBossesWithDeaths_CompletesWithoutFlawless()
    {
        var factory = await SeedAsync(Progression.Slugs
            .Select((slug, index) => (slug, true, index == 0 ? (int?)3 : null))
            .ToArray());
        var service = new AchievementService(factory);

        var summary = await service.EvaluateAsync("user:1");

        Assert.True(summary.Completed);
        Assert.Equal(18, summary.Defeated);
        Assert.Equal(3, summary.TotalDeaths);
        Assert.NotNull(summary.UpdatedAtUtc);
        Assert.Equal("Maestro de Terraria", summary.Title);

        Assert.True(Find(summary, "completionist").Unlocked);
        Assert.True(Find(summary, "moon-lord").Unlocked);
        Assert.True(Find(summary, "hardmode").Unlocked);
        Assert.False(Find(summary, "flawless").Unlocked);
    }

    [Fact]
    public async Task Evaluate_AllBossesWithoutDeaths_UnlocksFlawlessAndItsTitle()
    {
        var factory = await SeedAsync(Progression.Slugs.Select(s => (s, true, (int?)null)).ToArray());
        var service = new AchievementService(factory);

        var summary = await service.EvaluateAsync("user:1");

        Assert.True(summary.Completed);
        Assert.Equal(0, summary.TotalDeaths);
        Assert.True(Find(summary, "flawless").Unlocked);
        Assert.Equal("Leyenda sin muerte", summary.Title);
        Assert.Equal(7, summary.UnlockedCount);
    }

    [Fact]
    public async Task Evaluate_NonCanonicalBoss_DoesNotCountTowardsCompletion()
    {
        var factory = await SeedAsync(
            ("king-slime", true, null),
            ("frost-moon", true, null),
            ("pumpkin-moon", true, null));
        var service = new AchievementService(factory);

        var summary = await service.EvaluateAsync("user:1");

        Assert.Equal(1, summary.Defeated);
        Assert.Equal(18, summary.Total);
        Assert.Equal(1, Find(summary, "first-blood").Progress);
    }

    private static WikiTerra.Core.Abstractions.AchievementDto Find(
        WikiTerra.Core.Abstractions.RewardSummaryDto summary, string key) =>
        Assert.Single(summary.Achievements, a => a.Key == key);

    private static async Task<TestDbContextFactory> SeedAsync(
        params (string Slug, bool Defeated, int? Deaths)[] entries)
    {
        var factory = new TestDbContextFactory();
        await using var db = factory.CreateDbContext();

        var board = new ProgressBoard
        {
            Token = "user:1",
            CreatedAtUtc = DateTime.UtcNow.AddDays(-1),
            UpdatedAtUtc = DateTime.UtcNow
        };

        foreach (var (slug, defeated, deaths) in entries)
        {
            board.Entries.Add(new ProgressEntry
            {
                BossSlug = slug,
                Defeated = defeated,
                Deaths = deaths,
                UpdatedAtUtc = DateTime.UtcNow
            });
        }

        db.ProgressBoards.Add(board);
        await db.SaveChangesAsync();

        return factory;
    }

    private sealed class TestDbContextFactory : IDbContextFactory<WikiTerraDbContext>
    {
        private readonly DbContextOptions<WikiTerraDbContext> _options =
            new DbContextOptionsBuilder<WikiTerraDbContext>()
                .UseInMemoryDatabase("rewards-" + Guid.NewGuid())
                .Options;

        public WikiTerraDbContext CreateDbContext() => new(_options);

        public Task<WikiTerraDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }
}
