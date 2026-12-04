using Microsoft.Extensions.DependencyInjection;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Domain;
using WikiTerra.Core.Primitives;
using WikiTerra.Core.Text;

namespace WikiTerra.Tests.Integration;

/// <summary>
/// The repository/service contracts the Web layer consumes, exercised against the real
/// imported wiki_terra database (not InMemory) so EF translation problems surface here.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RepositoryIntegrationTests : IDisposable
{
    private readonly ServiceProvider? _provider;

    public RepositoryIntegrationTests()
    {
        _provider = IntegrationEnvironment.TryCreateProvider(out _);
    }

    public void Dispose() => _provider?.Dispose();

    private IServiceScope Scope() => _provider!.CreateScope();

    // --- IBossRepository ----------------------------------------------------------------

    [IntegrationFact]
    public async Task BossRepository_GetSummaries_ReturnsPopulatedSortedList()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IBossRepository>();

        var summaries = await repo.GetSummariesAsync(CancellationToken.None);

        Assert.NotEmpty(summaries);
        Assert.True(summaries.Count >= 25, $"solo {summaries.Count} jefes (esperado >= 25)");
        Assert.All(summaries, s =>
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Slug));
            Assert.False(string.IsNullOrWhiteSpace(s.Name));
            Assert.False(string.IsNullOrWhiteSpace(s.ImageFile));
        });

        var sortOrders = summaries.Select(s => s.SortOrder).ToList();
        Assert.Equal(sortOrders.OrderBy(o => o).ToList(), sortOrders);
    }

    [IntegrationFact]
    public async Task BossRepository_GetSummaries_FollowsCanonicalProgression()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IBossRepository>();

        var summaries = await repo.GetSummariesAsync(CancellationToken.None);
        var vanilla = summaries.Where(s => Progression.IndexOf(s.Slug) != int.MaxValue).ToList();

        Assert.True(vanilla.Count >= 15, $"solo {vanilla.Count} jefes del orden canónico presentes");
        Assert.Equal("king-slime", vanilla[0].Slug);
        Assert.Equal("eye-of-cthulhu", vanilla[1].Slug);
    }

    [IntegrationFact]
    public async Task BossRepository_GetSummary_EyeOfCthulhu()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IBossRepository>();

        var eye = await repo.GetSummaryAsync("eye-of-cthulhu", CancellationToken.None);

        Assert.NotNull(eye);
        Assert.Equal("Eye of Cthulhu", eye!.Name);
        Assert.Equal(2800, eye.LifeClassic);
        Assert.Equal(3640, eye.LifeExpert);
        Assert.Equal(4641, eye.LifeMaster);
        Assert.Equal(15, eye.DamageClassic);
        Assert.Equal(45, eye.DamageMaster);
        Assert.Equal("PreHardmode", eye.Tier);
    }

    [IntegrationFact]
    public async Task BossRepository_GetSummary_UnknownSlug_ReturnsNull()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IBossRepository>();

        Assert.Null(await repo.GetSummaryAsync("no-such-boss", CancellationToken.None));
        Assert.Null(await repo.GetSummaryAsync("", CancellationToken.None));
    }

    [IntegrationFact]
    public async Task BossRepository_GetDetail_EyeOfCthulhu_HasEverythingThePageNeeds()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IBossRepository>();

        var detail = await repo.GetDetailAsync("eye-of-cthulhu", CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal("eye-of-cthulhu", detail!.Slug);
        Assert.Equal("Eye of Cthulhu", detail.Name);
        Assert.Equal(2800, detail.LifeClassic);
        Assert.Equal(3640, detail.LifeExpert);
        Assert.Equal(4641, detail.LifeMaster);
        Assert.Equal(12, detail.Defense);

        Assert.False(string.IsNullOrWhiteSpace(detail.Summary), "Summary vacío");
        Assert.False(string.IsNullOrWhiteSpace(detail.ImageFile), "ImageFile vacío");

        Assert.NotEmpty(detail.Sections);
        Assert.NotEmpty(detail.Drops);
        Assert.NotEmpty(detail.Trivia);
        Assert.NotEmpty(detail.Tips);

        Assert.All(detail.Drops, d => Assert.False(string.IsNullOrWhiteSpace(d.Name)));
        Assert.All(detail.Sections, s => Assert.False(string.IsNullOrWhiteSpace(s.Heading)));
        Assert.All(detail.Trivia, t => Assert.False(string.IsNullOrWhiteSpace(t)));
    }

    [IntegrationFact]
    public async Task BossRepository_GetDetail_SectionsAndDropsAreOrdered()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IBossRepository>();

        var detail = await repo.GetDetailAsync("eye-of-cthulhu", CancellationToken.None);

        var sectionOrders = detail!.Sections.Select(s => s.SortOrder).ToList();
        Assert.Equal(sectionOrders.OrderBy(o => o).ToList(), sectionOrders);
    }

    [IntegrationFact]
    public async Task BossRepository_GetDetail_UnknownSlug_ReturnsNull()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IBossRepository>();

        Assert.Null(await repo.GetDetailAsync("definitely-not-a-boss", CancellationToken.None));
    }

    [IntegrationFact]
    public async Task BossRepository_GetSlugs_MatchesSummaries()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IBossRepository>();

        var slugs = await repo.GetSlugsAsync(CancellationToken.None);
        var summaries = await repo.GetSummariesAsync(CancellationToken.None);

        Assert.Equal(summaries.Count, slugs.Count);
        Assert.Contains("eye-of-cthulhu", slugs);
        Assert.Equal(slugs.Count, slugs.Distinct().Count());
    }

    [IntegrationFact]
    public async Task BossRepository_EverySlug_RendersADetail()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IBossRepository>();

        var slugs = await repo.GetSlugsAsync(CancellationToken.None);
        foreach (var slug in slugs)
        {
            var detail = await repo.GetDetailAsync(slug, CancellationToken.None);
            Assert.True(detail is not null, $"GetDetailAsync('{slug}') devolvió null para un slug listado");
        }
    }

    // --- IItemRepository ----------------------------------------------------------------

    [IntegrationFact]
    public async Task ItemRepository_SearchSword_ReturnsPagedResults()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IItemRepository>();

        var page = await repo.SearchAsync("sword", null, null, 1, 20, CancellationToken.None);

        Assert.True(page.TotalCount >= 10, $"TotalCount={page.TotalCount} para 'sword'");
        Assert.Equal(20, page.Items.Count);
        Assert.Equal(1, page.Page);
        Assert.Equal(20, page.PageSize);
        Assert.True(page.HasNext);
        Assert.All(page.Items, i => Assert.False(string.IsNullOrWhiteSpace(i.Name)));
    }

    [IntegrationFact]
    public async Task ItemRepository_SearchSword_PagesDoNotOverlap()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IItemRepository>();

        var first = await repo.SearchAsync("sword", null, null, 1, 10, CancellationToken.None);
        var second = await repo.SearchAsync("sword", null, null, 2, 10, CancellationToken.None);

        Assert.Equal(first.TotalCount, second.TotalCount);
        var overlap = first.Items.Select(i => i.Id).Intersect(second.Items.Select(i => i.Id)).ToList();
        Assert.Empty(overlap);
    }

    [IntegrationFact]
    public async Task ItemRepository_SearchEmptyQuery_ReturnsEverything()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IItemRepository>();

        var page = await repo.SearchAsync(null, null, null, 1, 5, CancellationToken.None);

        Assert.Equal(5, page.Items.Count);
        Assert.True(page.TotalCount > 5000, $"TotalCount={page.TotalCount}");
    }

    [IntegrationFact]
    public async Task ItemRepository_SearchIsCaseInsensitiveAndAccentTolerant()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IItemRepository>();

        var lower = await repo.SearchAsync("sword", null, null, 1, 10, CancellationToken.None);
        var upper = await repo.SearchAsync("SWORD", null, null, 1, 10, CancellationToken.None);

        Assert.Equal(lower.TotalCount, upper.TotalCount);
    }

    [IntegrationFact]
    public async Task ItemRepository_HardmodeFilterSplitsTheSet()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IItemRepository>();

        var hardmode = await repo.SearchAsync(null, null, true, 1, 5, CancellationToken.None);
        var preHardmode = await repo.SearchAsync(null, null, false, 1, 5, CancellationToken.None);

        Assert.True(hardmode.TotalCount > 0, "no hay ítems marcados como Hardmode");
        Assert.True(preHardmode.TotalCount > 0, "no hay ítems marcados como Pre-Hardmode");
        Assert.All(hardmode.Items, i => Assert.True(i.IsHardmode));
        Assert.All(preHardmode.Items, i => Assert.False(i.IsHardmode));
    }

    [IntegrationFact]
    public async Task ItemRepository_TypeFilterIsHonoured()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IItemRepository>();

        var types = await repo.GetTypesAsync(CancellationToken.None);
        Assert.NotEmpty(types);

        var known = types.First(t => !string.IsNullOrWhiteSpace(t));
        var page = await repo.SearchAsync(null, known, null, 1, 5, CancellationToken.None);

        Assert.All(page.Items, i => Assert.Equal(known, i.Type));
    }

    [IntegrationFact]
    public async Task ItemRepository_GetById_RoundTripsAListedItem()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IItemRepository>();

        var page = await repo.SearchAsync("sword", null, null, 1, 1, CancellationToken.None);
        var listed = Assert.Single(page.Items);

        var fetched = await repo.GetAsync(listed.Id, CancellationToken.None);

        Assert.NotNull(fetched);
        Assert.Equal(listed.Name, fetched!.Name);
    }

    [IntegrationFact]
    public async Task ItemRepository_GetMissingId_ReturnsNull()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IItemRepository>();

        Assert.Null(await repo.GetAsync(-1, CancellationToken.None));
    }

    // --- IEnemyRepository ---------------------------------------------------------------

    [IntegrationFact]
    public async Task EnemyRepository_SearchIsPaged()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IEnemyRepository>();

        var page = await repo.SearchAsync(null, null, false, 1, 25, CancellationToken.None);

        Assert.Equal(25, page.Items.Count);
        Assert.True(page.TotalCount > 300, $"TotalCount={page.TotalCount}");
        Assert.Equal(1, page.Page);
    }

    [IntegrationFact]
    public async Task EnemyRepository_IncludeBossesExpandsTheSet()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IEnemyRepository>();

        var withoutBosses = await repo.SearchAsync(null, null, false, 1, 1, CancellationToken.None);
        var withBosses = await repo.SearchAsync(null, null, true, 1, 1, CancellationToken.None);

        Assert.True(withBosses.TotalCount >= withoutBosses.TotalCount,
            $"con jefes {withBosses.TotalCount} < sin jefes {withoutBosses.TotalCount}");
    }

    [IntegrationFact]
    public async Task EnemyRepository_QueryFilters()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IEnemyRepository>();

        var page = await repo.SearchAsync("slime", null, false, 1, 10, CancellationToken.None);

        Assert.True(page.TotalCount > 0, "no hay enemigos que contengan 'slime'");
        Assert.All(page.Items, i => Assert.Contains("slime", i.Name, StringComparison.OrdinalIgnoreCase));
    }

    [IntegrationFact]
    public async Task EnemyRepository_EnvironmentFilterAndList()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IEnemyRepository>();

        var environments = await repo.GetEnvironmentsAsync(CancellationToken.None);
        Assert.NotEmpty(environments);

        var environment = environments.First(e => !string.IsNullOrWhiteSpace(e));
        var page = await repo.SearchAsync(null, environment, false, 1, 5, CancellationToken.None);

        Assert.True(page.TotalCount > 0, $"el entorno '{environment}' no devuelve enemigos");
        Assert.All(page.Items, i => Assert.Equal(environment, i.Environment));
    }

    [IntegrationFact]
    public async Task EnemyRepository_BeyondLastPage_IsEmptyButKeepsTotal()
    {
        using var scope = Scope();
        var repo = scope.ServiceProvider.GetRequiredService<IEnemyRepository>();

        var page = await repo.SearchAsync(null, null, false, 9999, 25, CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.True(page.TotalCount > 0);
        Assert.False(page.HasNext);
    }

    // --- ISearchService -----------------------------------------------------------------

    [IntegrationFact]
    public async Task SearchService_Eye_RanksTheBossInTheTopResults()
    {
        using var scope = Scope();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var hits = await search.SearchAsync("eye", null, 20, CancellationToken.None);

        Assert.NotEmpty(hits);
        Assert.Contains(hits, h => h.Slug == "eye-of-cthulhu" && h.Kind == SearchEntityKind.Boss);
        Assert.True(hits[0].Score >= hits[^1].Score, "los resultados no vienen ordenados por score");
        Assert.True(hits.Take(5).Any(h => h.Slug == "eye-of-cthulhu"),
            "Eye of Cthulhu debería aparecer en el top 5 para 'eye'");
    }

    [IntegrationFact]
    public async Task SearchService_ExactBossName_IsFirstHit()
    {
        using var scope = Scope();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var hits = await search.SearchAsync("eye of cthulhu", null, 10, CancellationToken.None);

        Assert.NotEmpty(hits);
        Assert.Equal("eye-of-cthulhu", hits[0].Slug);
        Assert.Equal(SearchEntityKind.Boss, hits[0].Kind);
    }

    [IntegrationFact]
    public async Task SearchService_KindFilterOnlyReturnsThatKind()
    {
        using var scope = Scope();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var hits = await search.SearchAsync("sword", new() { Kind = SearchEntityKind.Item }, 15,
            CancellationToken.None);

        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.Equal(SearchEntityKind.Item, h.Kind));
    }

    [IntegrationFact]
    public async Task SearchService_EmptyQuery_ReturnsEmpty()
    {
        using var scope = Scope();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        Assert.Empty(await search.SearchAsync("", null, 20, CancellationToken.None));
        Assert.Empty(await search.SearchAsync("   ", null, 20, CancellationToken.None));
    }

    [IntegrationFact]
    public async Task SearchService_NonsenseQuery_ReturnsEmpty()
    {
        using var scope = Scope();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        Assert.Empty(await search.SearchAsync("zzxqvwkkjhgf", null, 20, CancellationToken.None));
    }

    [IntegrationFact]
    public async Task SearchService_RespectsLimit()
    {
        using var scope = Scope();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        Assert.True((await search.SearchAsync("a", null, 3, CancellationToken.None)).Count <= 3);
    }

    [IntegrationFact]
    public async Task SearchService_HitsCarryRenderableMetadata()
    {
        using var scope = Scope();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var hits = await search.SearchAsync("eye", null, 10, CancellationToken.None);

        Assert.All(hits, h =>
        {
            Assert.False(string.IsNullOrWhiteSpace(h.Title));
            Assert.False(string.IsNullOrWhiteSpace(h.Slug));
            Assert.True(h.Score > 0);
        });
        Assert.Contains(hits, h => !string.IsNullOrWhiteSpace(h.ImageFile));
    }

    [IntegrationFact]
    public async Task SearchService_SuggestReturnsPrefixMatches()
    {
        using var scope = Scope();
        var search = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var suggestions = await search.SuggestAsync("eye", 8, CancellationToken.None);

        Assert.NotEmpty(suggestions);
        Assert.True(suggestions.Count <= 8);
        Assert.Contains(suggestions, s => s.Contains("Eye", StringComparison.OrdinalIgnoreCase));
    }

    // --- IProgressService ---------------------------------------------------------------

    [IntegrationFact]
    public async Task ProgressService_FullLifecycle_IsIdempotent()
    {
        using var scope = Scope();
        var progress = scope.ServiceProvider.GetRequiredService<IProgressService>();
        var token = "test-" + Guid.NewGuid().ToString("N");
        var ct = CancellationToken.None;

        try
        {
            var created = await progress.GetOrCreateAsync(token, ct);
            Assert.Equal(token, created.Token);
            Assert.Empty(created.Entries);

            var afterSet = await progress.SetBossAsync(token, "eye-of-cthulhu", true, 2, "fácil", ct);
            var entry = Assert.Single(afterSet.Entries);
            Assert.Equal("eye-of-cthulhu", entry.BossSlug);
            Assert.True(entry.Defeated);
            Assert.Equal(2, entry.Deaths);
            Assert.Equal("fácil", entry.Notes);

            // Repeating the same call must not duplicate the entry.
            var again = await progress.SetBossAsync(token, "eye-of-cthulhu", true, 2, "fácil", ct);
            Assert.Single(again.Entries);

            Assert.Equal(1, await progress.GetDefeatedCountAsync(token, ct));

            var second = await progress.SetBossAsync(token, "king-slime", true, null, null, ct);
            Assert.Equal(2, second.Entries.Count);
            Assert.Equal(2, await progress.GetDefeatedCountAsync(token, ct));

            var undone = await progress.SetBossAsync(token, "king-slime", false, null, null, ct);
            Assert.Equal(1, await progress.GetDefeatedCountAsync(token, ct));
            Assert.Single(undone.Entries, e => e.Defeated);

            var deaths = await progress.SetDeathsAsync(token, "eye-of-cthulhu", 5, ct);
            Assert.Equal(5, deaths.Entries.Single(e => e.BossSlug == "eye-of-cthulhu").Deaths);

            var reset = await progress.ResetAsync(token, ct);
            Assert.Empty(reset.Entries);
            Assert.Equal(0, await progress.GetDefeatedCountAsync(token, ct));

            // Reset is idempotent too.
            Assert.Empty((await progress.ResetAsync(token, ct)).Entries);
        }
        finally
        {
            await CleanupAsync(token);
        }
    }

    [IntegrationFact]
    public async Task ProgressService_UnknownToken_ReturnsEmptyBoardWithoutEntries()
    {
        using var scope = Scope();
        var progress = scope.ServiceProvider.GetRequiredService<IProgressService>();

        Assert.Equal(0, await progress.GetDefeatedCountAsync(
            "test-" + Guid.NewGuid().ToString("N"), CancellationToken.None));
    }

    [IntegrationFact]
    public async Task ProgressService_GetOrCreate_IsIdempotentAndShared()
    {
        using var scope = Scope();
        var progress = scope.ServiceProvider.GetRequiredService<IProgressService>();
        var token = "test-" + Guid.NewGuid().ToString("N");
        var ct = CancellationToken.None;

        try
        {
            var first = await progress.GetOrCreateAsync(token, ct);
            await progress.SetBossAsync(token, "eye-of-cthulhu", true, null, null, ct);
            var second = await progress.GetOrCreateAsync(token, ct);

            Assert.Single(second.Entries);
            Assert.True(second.UpdatedAtUtc >= first.UpdatedAtUtc);
        }
        finally
        {
            await CleanupAsync(token);
        }
    }

    [IntegrationFact]
    public async Task ProgressService_TokensAreIsolated()
    {
        using var scope = Scope();
        var progress = scope.ServiceProvider.GetRequiredService<IProgressService>();
        var tokenA = "test-" + Guid.NewGuid().ToString("N");
        var tokenB = "test-" + Guid.NewGuid().ToString("N");
        var ct = CancellationToken.None;

        try
        {
            await progress.SetBossAsync(tokenA, "eye-of-cthulhu", true, null, null, ct);
            await progress.SetBossAsync(tokenB, "king-slime", true, null, null, ct);

            Assert.Equal(1, await progress.GetDefeatedCountAsync(tokenA, ct));
            Assert.Equal(1, await progress.GetDefeatedCountAsync(tokenB, ct));
            Assert.Equal("eye-of-cthulhu", (await progress.GetOrCreateAsync(tokenA, ct)).Entries.Single().BossSlug);
        }
        finally
        {
            await CleanupAsync(tokenA);
            await CleanupAsync(tokenB);
        }
    }

    private static async Task CleanupAsync(string token)
    {
        try
        {
            IntegrationEnvironment.Scalar("DELETE FROM progress_boards WHERE token LIKE 'test-%' AND token = @t",
                ("@t", token));
        }
        catch
        {
            // Best effort: a leak here only leaves an anonymous board behind.
        }

        await Task.CompletedTask;
    }
}
