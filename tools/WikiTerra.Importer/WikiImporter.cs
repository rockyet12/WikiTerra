using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WikiTerra.Core.Abstractions;
using WikiTerra.Core.Domain;
using WikiTerra.Core.Dtos;
using WikiTerra.Core.Entities;
using WikiTerra.Core.Primitives;
using WikiTerra.Core.Text;
using WikiTerra.Data;
using WikiTerra.Data.Wiki;
using WikiTerra.Importer.Translation;

namespace WikiTerra.Importer;

public sealed class WikiImporter(
    IDbContextFactory<WikiTerraDbContext> factory,
    IWikiDataSource wiki,
    ILogger<WikiImporter> logger)
{
    private readonly List<string> _warnings = [];
    private int _images;

    public async Task<ImportReportDto?> RunAsync(ImporterOptions options, CancellationToken ct)
    {
        var mediaDir = ImporterHost.ResolveMediaDirectory(options);
        Directory.CreateDirectory(mediaDir);
        logger.LogInformation("Caché de imágenes: {Dir}", mediaDir);

        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Database.MigrateAsync(ct);

        if (options.ImagesOnly)
        {
            var cached = await DownloadMissingImagesAsync(db, mediaDir, options, ct);
            logger.LogInformation("Imágenes descargadas: {Count}", cached);
            return new ImportReportDto(0, 0, 0, 0, cached, _warnings);
        }

        var bossCount = await ImportBossesAsync(db, options, mediaDir, ct);
        var enemyCount = await ImportEnemiesAsync(db, options, mediaDir, ct);
        var itemCount = await ImportItemsAsync(db, options, mediaDir, ct);

        if (options.Translate)
            await TranslateContentAsync(db, options.TranslateLimit ?? int.MaxValue, ct);

        var searchCount = await RebuildSearchAsync(db, ct);

        var report = new ImportReportDto(bossCount, itemCount, enemyCount, searchCount, _images, _warnings);

        logger.LogInformation(
            "Import completo — jefes: {Bosses}, ítems: {Items}, enemigos: {Enemies}, búsqueda: {Search}, imágenes: {Images}",
            report.Bosses, report.Items, report.Enemies, report.SearchEntries, report.Images);

        foreach (var warning in _warnings.Take(20)) logger.LogWarning("aviso: {Warning}", warning);
        if (_warnings.Count > 20) logger.LogWarning("… y {More} avisos más", _warnings.Count - 20);

        return report;
    }

    public async Task TranslateOnlyAsync(int limit, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Database.MigrateAsync(ct);

        await TranslateContentAsync(db, limit, ct);
        var searchCount = await RebuildSearchAsync(db, ct);

        logger.LogInformation("Búsqueda reconstruida tras la traducción: {Count}", searchCount);
    }

    /// <summary>
    /// Translates the English wiki content in place. Each row carries a Translated flag, so an
    /// interrupted run resumes where it stopped and rows imported later are retranslated.
    /// Proper nouns (boss/item/enemy names) are protected from the translator.
    /// </summary>
    private async Task TranslateContentAsync(WikiTerraDbContext db, int limit, CancellationToken ct)
    {
        var names = new List<string>();
        names.AddRange(await db.Bosses.AsNoTracking().Select(b => b.Name).ToListAsync(ct));
        names.AddRange(await db.Items.AsNoTracking().Select(i => i.Name).ToListAsync(ct));
        names.AddRange(await db.Enemies.AsNoTracking().Select(e => e.Name).ToListAsync(ct));

        var protector = new ProperNameProtector(names);
        var translator = new TranslationClient(protector);
        logger.LogInformation("Traducción: {Names} nombres propios protegidos", protector.Count);

        var bossDone = 0;
        foreach (var boss in await db.Bosses.Where(b => !b.Translated)
                     .OrderBy(b => b.SortOrder).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var summary = boss.Summary;
            var summoning = boss.Summoning;

            try
            {
                boss.Summary = await translator.TranslateAsync(summary, ct);
                boss.Summoning = await translator.TranslateAsync(summoning, ct);
                boss.Translated = true;
                bossDone++;

                if (bossDone % 5 == 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                boss.Summary = summary;
                boss.Summoning = summoning;
                logger.LogWarning(ex, "No se pudo traducir el jefe {Name}", boss.Name);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Jefes traducidos: {Count}", bossDone);

        var sectionDone = 0;
        foreach (var section in await db.BossSections.Where(s => !s.Translated)
                     .OrderBy(s => s.Id).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var body = section.Body;

            try
            {
                section.Body = await translator.TranslateAsync(body, ct);
                section.Translated = true;
                sectionDone++;

                if (sectionDone % 20 == 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                section.Body = body;
                logger.LogWarning(ex, "No se pudo traducir la sección {Heading}", section.Heading);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Secciones traducidas: {Count}", sectionDone);

        var tipDone = 0;
        foreach (var tip in await db.BossTips.Where(t => !t.Translated)
                     .OrderBy(t => t.Id).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var text = tip.Text;

            try
            {
                tip.Text = await translator.TranslateAsync(text, ct);
                tip.Translated = true;
                tipDone++;

                if (tipDone % 20 == 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                tip.Text = text;
                logger.LogWarning(ex, "No se pudo traducir un consejo del jefe {BossId}", tip.BossId);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Consejos traducidos: {Count}", tipDone);

        var triviaDone = 0;
        foreach (var trivia in await db.BossTrivia.Where(t => !t.Translated)
                     .OrderBy(t => t.Id).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var text = trivia.Text;

            try
            {
                trivia.Text = await translator.TranslateAsync(text, ct);
                trivia.Translated = true;
                triviaDone++;

                if (triviaDone % 20 == 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                trivia.Text = text;
                logger.LogWarning(ex, "No se pudo traducir una curiosidad del jefe {BossId}", trivia.BossId);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Curiosidades traducidas: {Count}", triviaDone);

        var typeCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var buyCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var sellCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var itemDone = 0;

        async Task<string> CachedPlainAsync(Dictionary<string, string> cache, string value)
        {
            if (cache.TryGetValue(value, out var translated)) return translated;

            var result = await translator.TranslatePlainAsync(value, ct);
            cache[value] = result;
            return result;
        }

        foreach (var item in await db.Items.Where(i => !i.Translated)
                     .OrderBy(i => i.Id).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var original = (item.Type, item.Tooltip, item.BuyPrice, item.SellPrice);

            try
            {
                if (!string.IsNullOrWhiteSpace(item.Type))
                    item.Type = Clip.To(await CachedPlainAsync(typeCache, item.Type!), 200);

                if (!string.IsNullOrWhiteSpace(item.BuyPrice))
                    item.BuyPrice = Clip.To(
                        await CachedPlainAsync(buyCache, NormalizePrice(item.BuyPrice!)), 120);

                if (!string.IsNullOrWhiteSpace(item.SellPrice))
                    item.SellPrice = Clip.To(
                        await CachedPlainAsync(sellCache, NormalizePrice(item.SellPrice!)), 120);

                if (!string.IsNullOrWhiteSpace(item.Tooltip))
                    item.Tooltip = await translator.TranslateAsync(item.Tooltip, ct);

                item.Translated = true;
                itemDone++;

                if (itemDone % 25 == 0)
                {
                    await db.SaveChangesAsync(ct);
                    logger.LogInformation("Ítems traducidos: {Count}", itemDone);
                }
            }
            catch (Exception ex)
            {
                (item.Type, item.Tooltip, item.BuyPrice, item.SellPrice) = original;
                logger.LogWarning(ex, "No se pudo traducir el ítem {Name}", item.Name);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Ítems traducidos: {Count}", itemDone);

        var typesCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var environmentCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var aiCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var enemyDone = 0;

        foreach (var enemy in await db.Enemies.Where(e => !e.Translated)
                     .OrderBy(e => e.Id).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var original = (enemy.Types, enemy.Environment, enemy.Ai);

            try
            {
                if (!string.IsNullOrWhiteSpace(enemy.Types))
                    enemy.Types = Clip.To(await CachedPlainAsync(typesCache, enemy.Types!), 240);

                if (!string.IsNullOrWhiteSpace(enemy.Environment))
                    enemy.Environment = Clip.To(
                        await CachedPlainAsync(environmentCache, enemy.Environment!), 240);

                if (!string.IsNullOrWhiteSpace(enemy.Ai))
                    enemy.Ai = Clip.To(await translator.TranslateAsync(enemy.Ai, ct), 160);

                enemy.Translated = true;
                enemyDone++;

                if (enemyDone % 25 == 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                (enemy.Types, enemy.Environment, enemy.Ai) = original;
                logger.LogWarning(ex, "No se pudo traducir el enemigo {Name}", enemy.Name);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Enemigos traducidos: {Count}", enemyDone);

        var quantityCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var rateCache = new Dictionary<string, string>(StringComparer.Ordinal);
        var dropDone = 0;

        foreach (var drop in await db.BossDrops.Where(d => !d.Translated)
                     .OrderBy(d => d.Id).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var original = (drop.Quantity, drop.Rate);

            try
            {
                if (!string.IsNullOrWhiteSpace(drop.Quantity))
                    drop.Quantity = Clip.To(
                        await CachedPlainAsync(quantityCache, drop.Quantity!), 80);

                if (!string.IsNullOrWhiteSpace(drop.Rate))
                    drop.Rate = Clip.To(await CachedPlainAsync(rateCache, drop.Rate!), 80);

                drop.Translated = true;
                dropDone++;

                if (dropDone % 25 == 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                (drop.Quantity, drop.Rate) = original;
                logger.LogWarning(ex, "No se pudo traducir el drop {Name}", drop.Name);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Drops traducidos: {Count}", dropDone);

        var extraBossDone = 0;
        foreach (var boss in await db.Bosses.Where(b => !b.TranslatedExtra)
                     .OrderBy(b => b.SortOrder).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var original = (boss.Environment, boss.Ai, boss.Money, boss.Knockback);

            try
            {
                if (!string.IsNullOrWhiteSpace(boss.Environment))
                    boss.Environment = Clip.To(
                        await translator.TranslatePlainAsync(boss.Environment!, ct), 240);

                if (!string.IsNullOrWhiteSpace(boss.Ai))
                    boss.Ai = Clip.To(await translator.TranslateAsync(boss.Ai!, ct), 160);

                if (!string.IsNullOrWhiteSpace(boss.Money))
                    boss.Money = Clip.To(
                        await translator.TranslatePlainAsync(boss.Money!, ct), 160);

                if (!string.IsNullOrWhiteSpace(boss.Knockback))
                    boss.Knockback = Clip.To(
                        await translator.TranslatePlainAsync(boss.Knockback!, ct), 160);

                boss.TranslatedExtra = true;
                extraBossDone++;
                if (extraBossDone % 10 == 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                (boss.Environment, boss.Ai, boss.Money, boss.Knockback) = original;
                logger.LogWarning(ex, "No se pudieron traducir las etiquetas del jefe {Name}", boss.Name);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Etiquetas de jefes traducidas: {Count}", extraBossDone);

        var extraSectionDone = 0;
        foreach (var section in await db.BossSections.Where(s => !s.TranslatedExtra)
                     .OrderBy(s => s.Id).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var heading = section.Heading ?? "";

            try
            {
                if (!string.IsNullOrWhiteSpace(heading))
                    section.Heading = Clip.To(
                        await translator.TranslatePlainAsync(heading, ct), 200) ?? heading;

                section.TranslatedExtra = true;
                extraSectionDone++;
                if (extraSectionDone % 25 == 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                section.Heading = heading;
                logger.LogWarning(ex, "No se pudo traducir el título de la sección {Heading}", heading);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Títulos de secciones traducidos: {Count}", extraSectionDone);

        var extraEnemyDone = 0;
        foreach (var enemy in await db.Enemies.Where(e => !e.TranslatedExtra)
                     .OrderBy(e => e.Id).Take(limit).ToListAsync(ct))
        {
            if (translator.Unavailable) break;
            ct.ThrowIfCancellationRequested();
            var money = enemy.Money;

            try
            {
                if (!string.IsNullOrWhiteSpace(money))
                    enemy.Money = Clip.To(await translator.TranslatePlainAsync(money, ct), 160);

                enemy.TranslatedExtra = true;
                extraEnemyDone++;
                if (extraEnemyDone % 25 == 0) await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                enemy.Money = money;
                logger.LogWarning(ex, "No se pudo traducir el dinero del enemigo {Name}", enemy.Name);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Dinero de enemigos traducido: {Count}", extraEnemyDone);
        logger.LogInformation("Traducción completada: {Requests} solicitudes al traductor", translator.Requests);
    }

    private static string NormalizePrice(string value) => Regex
        .Replace(value
                .Replace("(Desktop, Console and Mobile versions)", "(versiones de PC, consola y móvil)")
                .Replace("(set)", "(conjunto)"),
            @"\b(GC|SC|CC)\b", match => match.Value switch
            {
                "GC" => "Gold",
                "SC" => "Silver",
                _ => "Copper"
            });
    private async Task<int> DownloadMissingImagesAsync(
        WikiTerraDbContext db, string mediaDir, ImporterOptions options, CancellationToken ct)
    {
        var priority = new List<string>();
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var items = await db.Items.AsNoTracking()
            .Where(i => i.ImageFile != null && i.ImageFile != "")
            .Select(i => new { i.Name, i.ImageFile })
            .ToListAsync(ct);

        var itemImages = items
            .Select(i => i.ImageFile!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var dropsWithoutImage = await db.BossDrops
            .Where(d => d.ImageFile == null || d.ImageFile == "")
            .ToListAsync(ct);

        if (dropsWithoutImage.Count > 0)
        {
            var byName = items
                .GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().ImageFile!, StringComparer.OrdinalIgnoreCase);

            var filled = 0;
            foreach (var drop in dropsWithoutImage)
            {
                if (!byName.TryGetValue(drop.Name, out var image)) continue;
                drop.ImageFile = image;
                filled++;
            }

            if (filled > 0)
            {
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Drops sin imagen completados desde ítems: {Count}", filled);
            }
        }

        // A handful of loot-table rows (e.g. "Golden furniture") are not items but still have
        // their own sprite file; try the plain "<drop>.png" name before giving up.
        var unresolvedDrops = dropsWithoutImage
            .Where(d => string.IsNullOrWhiteSpace(d.ImageFile))
            .ToList();

        var resolvedDrops = 0;
        foreach (var drop in unresolvedDrops)
        {
            var candidate = drop.Name + ".png";
            if (File.Exists(Path.Combine(mediaDir, SanitizeFileName(candidate))))
            {
                drop.ImageFile = candidate;
                resolvedDrops++;
                continue;
            }

            var bytes = await wiki.GetImageAsync(candidate, ct);
            if (bytes is null) continue;

            await SaveImageAsync(mediaDir, candidate, bytes);
            drop.ImageFile = candidate;
            resolvedDrops++;
        }

        if (resolvedDrops > 0)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Drops resueltos por nombre de archivo: {Count}", resolvedDrops);
        }

        var bosses = await db.Bosses.OrderBy(b => b.SortOrder).ToListAsync(ct);
        var bossGifsResolved = 0;

        foreach (var boss in bosses)
        {
            if (!string.IsNullOrWhiteSpace(boss.ImageFile) && wanted.Add(boss.ImageFile!))
                priority.Add(boss.ImageFile!);

            if (!string.IsNullOrWhiteSpace(boss.AnimatedImageFile))
            {
                if (wanted.Add(boss.AnimatedImageFile!)) priority.Add(boss.AnimatedImageFile!);
                continue;
            }

            // Cargo does not report an animated sprite for a few bosses that do have one
            // (Deerclops, Ice Queen); the canonical file is simply "<Page>.gif".
            var candidate = boss.Name + ".gif";
            if (File.Exists(Path.Combine(mediaDir, SanitizeFileName(candidate))))
            {
                boss.AnimatedImageFile = candidate;
                wanted.Add(candidate);
                priority.Add(candidate);
                bossGifsResolved++;
                continue;
            }

            var bytes = await wiki.GetImageAsync(candidate, ct);
            if (bytes is null) continue;

            await SaveImageAsync(mediaDir, candidate, bytes);
            boss.AnimatedImageFile = candidate;
            wanted.Add(candidate);
            priority.Add(candidate);
            bossGifsResolved++;
        }

        if (bossGifsResolved > 0)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("GIFs de jefe resueltos: {Count}", bossGifsResolved);
        }

        foreach (var drop in await db.BossDrops.AsNoTracking()
                     .Where(d => d.ImageFile != null && d.ImageFile != "")
                     .Select(d => d.ImageFile!)
                     .ToListAsync(ct))
        {
            if (wanted.Add(drop)) priority.Add(drop);
        }

        foreach (var enemy in await db.Enemies.AsNoTracking()
                     .Where(e => e.ImageFile != null && e.ImageFile != "")
                     .Select(e => e.ImageFile!)
                     .ToListAsync(ct))
        {
            if (wanted.Add(enemy)) priority.Add(enemy);
        }

        foreach (var item in itemImages) wanted.Add(item);

        var downloaded = 0;
        var already = 0;
        var processed = 0;
        var files = priority.Concat(itemImages).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        logger.LogInformation("Imágenes por revisar: {Total} ({Boss} de jefes/drops/enemigos, {Items} de ítems)",
            files.Count, priority.Count, itemImages.Count);

        // Bosses and drops are a few hundred files; item sprites are the long tail.
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            processed++;

            if (processed % 100 == 0)
            {
                logger.LogInformation("Imágenes: {Processed}/{Total} procesadas · {Downloaded} nuevas · {Already} ya estaban",
                    processed, files.Count, downloaded, already);
            }

            if (File.Exists(Path.Combine(mediaDir, SanitizeFileName(file))))
            {
                already++;
                continue;
            }

            var bytes = await wiki.GetImageAsync(file, ct);
            if (bytes is null) continue;

            await SaveImageAsync(mediaDir, file, bytes);
            downloaded++;
        }

        logger.LogInformation("Imágenes: {Downloaded} nuevas, {Already} ya cacheadas de {Total}",
            downloaded, already, wanted.Count);
        return downloaded;
    }

    private async Task<int> ImportBossesAsync(
        WikiTerraDbContext db, ImporterOptions options, string mediaDir, CancellationToken ct)
    {
        var raw = await wiki.GetBossesRawAsync(ct);
        if (raw.Count == 0)
        {
            _warnings.Add("Cargo NPCs no devolvió jefes; ¿está caída la wiki?");
            return 0;
        }
        // Group by page: multi-part bosses (Golem, Moon Lord) share one page.
        var pages = raw
            .GroupBy(r => r.PageName)
            .Select(g => new BossGroup(g.Key, g.ToList()))
            .ToList();

        var ordered = pages
            .OrderBy(g => ProgressionIndex(g.PageName))
            .ThenBy(g => g.PageName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (options.LimitBosses is { } limit) ordered = ordered.Take(limit).ToList();

        var sortOrder = 0;
        var imported = 0;

        foreach (var group in ordered)
        {
            ct.ThrowIfCancellationRequested();
            sortOrder++;

            try
            {
                var ok = await ImportBossAsync(db, group, sortOrder, mediaDir, options, ct);
                if (ok) imported++;
            }
            catch (Exception ex)
            {
                _warnings.Add($"{group.PageName}: {ex.Message}");
                logger.LogError(ex, "Fallo importando el jefe {Page}", group.PageName);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Jefes importados: {Count}", imported);
        return imported;
    }

    private async Task<bool> ImportBossAsync(
        WikiTerraDbContext db,
        BossGroup group,
        int sortOrder,
        string mediaDir,
        ImporterOptions options,
        CancellationToken ct)
    {
        var page = group.PageName;
        var slug = WikiText.Slugify(page);
        if (slug.Length == 0) return false;

        var article = await wiki.GetArticleAsync(page, ct);
        var infoboxHtml = await wiki.GetInfoboxHtmlAsync(page, ct);
        var infobox = InfoboxParser.Parse(infoboxHtml);

        // A page lists the boss itself next to its parts (The Hungry, Prime Cannon, Golem Fist).
        // Only the row tagged "boss" carries the real summon, stats and environment.
        var primary = SelectPrimaryRow(group.Rows);
        var summary = BuildSummary(article, page);
        var (lifeClassic, lifeExpert, lifeMaster) = ResolveLife(group.Rows, primary, infobox);
        var (damageClassic, damageExpert, damageMaster) = ResolveDamage(primary, infobox);
        var defense = ResolveDefense(primary, infobox);

        var boss = await db.Bosses
            .Include(b => b.Sections)
            .Include(b => b.Tips)
            .Include(b => b.Trivia)
            .Include(b => b.Drops)
            .FirstOrDefaultAsync(b => b.Slug == slug, ct);

        if (boss is null)
        {
            boss = new Boss { Slug = slug };
            db.Bosses.Add(boss);
        }
        else
        {
            db.BossSections.RemoveRange(boss.Sections);
            db.BossTips.RemoveRange(boss.Tips);
            db.BossTrivia.RemoveRange(boss.Trivia);
            db.BossDrops.RemoveRange(boss.Drops);
            boss.Sections.Clear();
            boss.Tips.Clear();
            boss.Trivia.Clear();
            boss.Drops.Clear();
        }

        boss.Name = Clip.Require(page, 200);
        boss.NpcId = primary.NpcId;
        boss.ImageFile = await ResolveBossImageAsync(page, primary, mediaDir, options, ct);
        boss.AnimatedImageFile = group.Rows
            .Select(r => WikiText.ExtractImageFile(r.ImageFile))
            .FirstOrDefault(f => f is not null && f.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            ?? await ResolveAnimatedBossImageAsync(page, mediaDir, ct);
        boss.Environment = Clip.To(NormalizeEnvironment(primary.Environment), 240);
        boss.Ai = Clip.To(primary.Ai, 160);
        boss.Tier = WikiText.ClassifyTier(primary.Environment, summary, page);
        boss.SortOrder = sortOrder;
        boss.LifeClassic = lifeClassic;
        boss.LifeExpert = lifeExpert;
        boss.LifeMaster = lifeMaster;
        boss.DamageClassic = damageClassic;
        boss.DamageExpert = damageExpert;
        boss.DamageMaster = damageMaster;
        boss.Defense = defense;
        boss.Knockback = Clip.To(WikiText.StripHtml(infobox.KnockbackRow) is { Length: > 0 } kb ? kb : primary.Knockback, 160);
        boss.Money = Clip.To(WikiText.StripHtml(infobox.MoneyRow), 160);
        boss.Immunities = primary.Immunities.Count == 0 ? null : string.Join("; ", primary.Immunities);
        boss.Summary = summary;
        boss.Summoning = FindSummoning(article);
        boss.Translated = false;
        boss.TranslatedExtra = false;

        AddSections(boss, article);
        AddTips(boss, article);
        AddTrivia(boss, article);
        await AddDropsAsync(db, boss, page, mediaDir, options, ct);

        return true;
    }

    private async Task<string?> ResolveBossImageAsync(
        string page, RawNpc primary, string mediaDir, ImporterOptions options, CancellationToken ct)
    {
        // Prefer the canonical "<Page>.png" sprite: it exists for every vanilla boss except the
        // Celestial Pillars, which only ship per-pillar files. Boss sprites are tiny and the
        // detail pages depend on them, so they are fetched even during a --skip-images run.
        var canonical = page + ".png";
        if (File.Exists(Path.Combine(mediaDir, canonical))) return canonical;

        var bytes = await wiki.GetImageAsync(canonical, ct);
        if (bytes is not null)
        {
            await SaveImageAsync(mediaDir, canonical, bytes);
            return canonical;
        }

        // Fall back to whatever file Cargo reports (already resolved to a URL-safe name). Boss
        // sprites are mandatory for the detail pages, so they are cached on every run.
        var fromCargo = WikiText.ExtractImageFile(primary.ImageFile);
        if (fromCargo is null) return canonical;
        if (File.Exists(Path.Combine(mediaDir, fromCargo))) return fromCargo;

        var cargoBytes = await wiki.GetImageAsync(fromCargo, ct);
        if (cargoBytes is not null)
        {
            await SaveImageAsync(mediaDir, fromCargo, cargoBytes);
            return fromCargo;
        }

        return canonical;
    }

    private async Task<string?> ResolveAnimatedBossImageAsync(
        string page, string mediaDir, CancellationToken ct)
    {
        var candidate = page + ".gif";
        if (File.Exists(Path.Combine(mediaDir, SanitizeFileName(candidate)))) return candidate;

        var bytes = await wiki.GetImageAsync(candidate, ct);
        if (bytes is null) return null;

        await SaveImageAsync(mediaDir, candidate, bytes);
        return candidate;
    }

    private async Task AddDropsAsync(
        WikiTerraDbContext db, Boss boss, string page, string mediaDir, ImporterOptions options, CancellationToken ct)
    {
        var drops = await wiki.GetDropsForAsync(page, ct);
        var sort = 0;

        foreach (var drop in drops)
        {
            var name = WikiText.StripHtml(drop.Name);
            if (string.IsNullOrWhiteSpace(name)) continue;

            var mode = drop.Master ? DropMode.Master : drop.Expert ? DropMode.Expert : DropMode.Normal;
            var imageFile = await ResolveItemImageAsync(name, mediaDir, options, ct);

            boss.Drops.Add(new BossDrop
            {
                Name = Clip.Require(name, 240),
                ItemId = drop.ItemId,
                ImageFile = imageFile,
                Quantity = Clip.To(NormalizeQuantity(drop.Quantity), 80),
                Rate = Clip.To(WikiText.StripHtml(drop.Rate), 80),
                Mode = mode,
                SortOrder = sort++
            });
        }
    }

    private async Task<string?> ResolveItemImageAsync(
        string itemName, string mediaDir, ImporterOptions options, CancellationToken ct)
    {
        var file = itemName + ".png";
        if (File.Exists(Path.Combine(mediaDir, file))) return file;
        if (options.SkipImages) return null;

        var bytes = await wiki.GetImageAsync(file, ct);
        if (bytes is null) return null;

        await SaveImageAsync(mediaDir, file, bytes);
        return file;
    }

    private async Task<int> ImportEnemiesAsync(
        WikiTerraDbContext db, ImporterOptions options, string mediaDir, CancellationToken ct)
    {
        var limit = options.LimitEnemies ?? 2000;
        IReadOnlyList<RawNpc> raw;
        try
        {
            raw = await wiki.GetEnemiesRawAsync(limit, ct);
        }
        catch (Exception ex)
        {
            _warnings.Add($"Cargo NPCs falló: {ex.Message}");
            return 0;
        }

        if (raw.Count == 0)
        {
            _warnings.Add("Cargo NPCs no devolvió enemigos.");
            return 0;
        }

        var existing = await db.Enemies.ToDictionaryAsync(e => e.Name, ct);
        var count = 0;

        // Cargo ships one row per NPC variant, so a page (Wall of Flesh) appears several times:
        // once for the boss and once per minion. Enemies are keyed by the page it belongs to.
        var pages = raw
            .GroupBy(npc => WikiText.Decode(npc.PageName))
            .Where(g => !string.IsNullOrWhiteSpace(g.Key))
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var page in pages)
        {
            ct.ThrowIfCancellationRequested();

            var name = page.Key;
            var rows = page.ToList();
            var primary = SelectPrimaryRow(rows);

            if (!existing.TryGetValue(name, out var enemy))
            {
                enemy = new Enemy { Name = name };
                db.Enemies.Add(enemy);
                existing[name] = enemy;
            }

            var (life, _, _) = WikiText.ParseModeStat(primary.LifeHtml);
            var (damage, _, _) = WikiText.ParseModeStat(primary.DamageHtml);
            var (defense, _, _) = WikiText.ParseModeStat(primary.DefenseHtml);

            enemy.NpcId = primary.NpcId;
            enemy.ImageFile = Clip.To(WikiText.ExtractImageFile(primary.ImageFile), 300);
            enemy.Types = Clip.To(primary.Types.Count == 0 ? null : string.Join(", ", primary.Types), 240);
            enemy.Environment = Clip.To(NormalizeEnvironment(primary.Environment), 240);
            enemy.Ai = Clip.To(primary.Ai, 160);
            enemy.Life = NonNegative(life);
            enemy.Damage = NonNegative(damage);
            enemy.Defense = NonNegative(defense);
            enemy.Knockback = Clip.To(primary.Knockback, 160);
            enemy.Money = Clip.To(WikiText.StripHtml(primary.Money), 160);
            enemy.Immunities = primary.Immunities.Count == 0 ? null : string.Join("; ", primary.Immunities);
            enemy.IsBoss = rows.Any(r => r.Types.Any(t => t.Contains("boss", StringComparison.OrdinalIgnoreCase)));
            enemy.Translated = false;
            enemy.TranslatedExtra = false;

            count++;

            if (count % 200 == 0)
            {
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Enemigos procesados: {Count}", count);
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Enemigos importados: {Count}", count);
        return count;
    }

    private async Task<int> ImportItemsAsync(
        WikiTerraDbContext db, ImporterOptions options, string mediaDir, CancellationToken ct)
    {
        var limit = options.LimitItems ?? 20000;
        IReadOnlyList<RawItem> raw;
        try
        {
            raw = await wiki.GetItemsRawAsync(limit, ct);
        }
        catch (Exception ex)
        {
            _warnings.Add($"Cargo Items falló: {ex.Message}");
            return 0;
        }

        if (raw.Count == 0)
        {
            _warnings.Add("Cargo Items no devolvió ítems.");
            return 0;
        }

        var existing = await db.Items.ToDictionaryAsync(i => i.Name, ct);
        var count = 0;

        foreach (var rawItem in raw)
        {
            ct.ThrowIfCancellationRequested();

            var name = WikiText.Decode(rawItem.Name);
            if (string.IsNullOrWhiteSpace(name)) continue;

            if (!existing.TryGetValue(name, out var item))
            {
                item = new Item { Name = name };
                db.Items.Add(item);
                existing[name] = item;
            }

            item.ItemId = rawItem.ItemId;
            item.InternalName = Clip.To(rawItem.InternalName, 160);
            item.ImageFile = Clip.To(rawItem.ImageFile, 300);
            item.Type = Clip.To(NormalizeItemType(rawItem.Type), 200);
            item.DamageType = Clip.To(rawItem.DamageType, 80);
            item.Damage = (int?)InStatRange(StripStats(rawItem.Damage), 0, 100_000);
            item.Defense = (int?)InStatRange(StripStats(rawItem.Defense), 0, 100_000);
            item.Rarity = (int?)InStatRange(rawItem.Rarity, -1, 15);
            item.StackSize = (int?)WikiText.ExtractNumber(rawItem.Stack);
            item.Tooltip = Clip.To(WikiText.StripHtml(rawItem.Tooltip), 2000);
            item.BuyPrice = Clip.To(WikiText.StripHtml(rawItem.Buy), 120);
            item.SellPrice = Clip.To(WikiText.StripHtml(rawItem.Sell), 120);
            item.UseTime = (int?)WikiText.ExtractNumber(rawItem.UseTime);
            item.IsHardmode = IsTruthy(rawItem.Hardmode);
            item.Translated = false;

            count++;

            if (count % 500 == 0)
            {
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Ítems procesados: {Count}", count);
            }
        }

        await db.SaveChangesAsync(ct);

        // Item sprites are small, so fill the cache for the ones the UI actually lists.
        if (!options.SkipImages)
        {
            var cached = 0;
            foreach (var item in existing.Values.Where(i => !string.IsNullOrWhiteSpace(i.ImageFile)).Take(1500))
            {
                ct.ThrowIfCancellationRequested();
                var file = item.ImageFile!;
                if (File.Exists(Path.Combine(mediaDir, file))) continue;

                var bytes = await wiki.GetImageAsync(file, ct);
                if (bytes is null) continue;

                await SaveImageAsync(mediaDir, file, bytes);
                if (++cached >= 1200) break;
            }

            logger.LogInformation("Sprites de ítems nuevos cacheados: {Count}", cached);
        }

        logger.LogInformation("Ítems importados: {Count}", count);
        return count;
    }

    /// <summary>
    /// Rebuilds the denormalized search index. Every row needs a non-trivial body (the UI shows
    /// a snippet), so cells that would be empty borrow the entity's own descriptive fields.
    /// </summary>
    private async Task<int> RebuildSearchAsync(WikiTerraDbContext db, CancellationToken ct)
    {
        await db.SearchEntries.ExecuteDeleteAsync(ct);

        var bosses = await db.Bosses
            .AsNoTracking()
            .Include(b => b.Tips)
            .Include(b => b.Trivia)
            .ToListAsync(ct);

        var entries = new List<SearchEntry>();

        foreach (var boss in bosses)
        {
            var body = string.Join("\n",
                new[] { boss.Summary, boss.Summoning }
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Concat(boss.Tips.Select(t => t.Text))
                    .Concat(boss.Trivia.Select(t => t.Text)));

            entries.Add(new SearchEntry
            {
                Kind = SearchEntityKind.Boss,
                Slug = boss.Slug,
                Title = boss.Name,
                Subtitle = string.Join(" · ", new[] { boss.Environment, WikiText.TierLabel(boss.Tier) }
                    .Where(s => !string.IsNullOrWhiteSpace(s))),
                ImageFile = boss.ImageFile,
                Keywords = $"jefe boss enemigo {boss.Name} {boss.Environment} {boss.Tier} {boss.Ai}".ToLowerInvariant(),
                Body = body
            });

            entries.Add(new SearchEntry
            {
                Kind = SearchEntityKind.Guide,
                Slug = "como-derrotar-" + boss.Slug,
                Title = "Cómo derrotar a " + boss.Name,
                Subtitle = "Guía y estrategia",
                ImageFile = boss.ImageFile,
                Keywords = $"guia estrategia derrotar vencer jefe {boss.Name} tips trivia".ToLowerInvariant(),
                Body = OrFallback(
                    string.Join("\n", boss.Tips.Select(t => t.Text)
                        .Append(boss.Summoning ?? "")
                        .Where(s => !string.IsNullOrWhiteSpace(s))),
                    body)
            });
        }

        var items = await db.Items.AsNoTracking().ToListAsync(ct);
        foreach (var item in items)
        {
            entries.Add(new SearchEntry
            {
                Kind = SearchEntityKind.Item,
                Slug = "item-" + item.Id.ToString(CultureInfo.InvariantCulture),
                Title = item.Name,
                Subtitle = item.Type,
                ImageFile = item.ImageFile,
                Keywords = $"item objeto {item.Name} {item.Type} {item.DamageType} {item.InternalName}".ToLowerInvariant(),
                Body = BuildItemBody(item)
            });
        }

        var enemies = await db.Enemies.AsNoTracking().Where(e => !e.IsBoss).ToListAsync(ct);
        foreach (var enemy in enemies)
        {
            entries.Add(new SearchEntry
            {
                Kind = SearchEntityKind.Enemy,
                Slug = "enemigo-" + enemy.Id.ToString(CultureInfo.InvariantCulture),
                Title = enemy.Name,
                Subtitle = enemy.Environment,
                ImageFile = enemy.ImageFile,
                Keywords = $"enemigo monstruo {enemy.Name} {enemy.Environment} {enemy.Types} {enemy.Ai}".ToLowerInvariant(),
                Body = OrFallback(
                    string.Join(" · ", new[] { enemy.Ai, enemy.Types }.Where(s => !string.IsNullOrWhiteSpace(s))),
                    $"Enemigo de Terraria — {enemy.Name}")
            });
        }

        const int batchSize = 500;
        for (var i = 0; i < entries.Count; i += batchSize)
        {
            db.SearchEntries.AddRange(entries.Skip(i).Take(batchSize));
            await db.SaveChangesAsync(ct);
        }

        logger.LogInformation("Entradas de búsqueda reconstruidas: {Count}", entries.Count);
        return entries.Count;
    }

    /// <summary>Text the search index can always show: falls back to a descriptive sentence.</summary>
    private static string OrFallback(string? body, string fallback)
        => string.IsNullOrWhiteSpace(body) ? fallback : body.Trim();

    private static string BuildItemBody(Item item)
    {
        if (!string.IsNullOrWhiteSpace(item.Tooltip)) return item.Tooltip!;

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(item.DamageType)) parts.Add(item.DamageType!);
        if (item.Damage is { } damage) parts.Add($"daño {damage}");
        if (item.Defense is { } defense) parts.Add($"defensa {defense}");
        if (!string.IsNullOrWhiteSpace(item.Type)) parts.Add(item.Type!);

        var stats = parts.Count == 0 ? "" : $" ({string.Join(", ", parts)})";
        return $"{item.Name} es un objeto de Terraria{stats}.";
    }

    private async Task SaveImageAsync(string mediaDir, string fileName, byte[] bytes)
    {
        var safeName = SanitizeFileName(fileName);
        var path = Path.Combine(mediaDir, safeName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, bytes);
        Interlocked.Increment(ref _images);
    }

    private static string SanitizeFileName(string fileName)
        => string.Join('_', fileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries))
            .Trim();

    private static string BuildSummary(RawArticle article, string page)
    {
        var intro = article.Intro;
        if (string.IsNullOrWhiteSpace(intro)) return $"{page} es un jefe de Terraria.";
        var firstParagraphs = intro.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Take(2);
        return string.Join("\n\n", firstParagraphs).Trim();
    }

    /// <summary>
    /// The row that represents the boss itself. A page also lists its limbs and minions
    /// (The Hungry, Prime Cannon, Golem Fist), so the summon row — the one tagged "boss"
    /// with the highest life — supplies the environment, AI and NPC id.
    /// </summary>
    private static RawNpc SelectPrimaryRow(IReadOnlyList<RawNpc> rows)
    {
        if (rows.Count == 1) return rows[0];

        var named = rows.Where(r => r.Types.Any(t =>
            t.Equals("boss", StringComparison.OrdinalIgnoreCase))).ToList();
        if (named.Count == 0) named = rows.ToList();

        return named
            .OrderByDescending(r => WikiText.ParseModeStat(r.LifeHtml).Classic ?? -1)
            .First();
    }

    /// <summary>The summon row plus the rendered infobox, whichever reports a damage value first.</summary>
    private static (double? Classic, double? Expert, double? Master) ResolveDamage(RawNpc primary, InfoboxStats infobox)
    {
        var fromCargo = WikiText.ParseModeStat(primary.DamageHtml);
        if (fromCargo.Classic is not null) return Monotonic(fromCargo.Classic, fromCargo.Expert, fromCargo.Master);

        var (classic, expert, master) = WikiText.ParseModeStat(infobox.DamageRow);
        return Monotonic(classic, expert, master);
    }

    private static double? ResolveDefense(RawNpc primary, InfoboxStats infobox)
    {
        var fromCargo = WikiText.ParseModeStat(primary.DefenseHtml).Classic;
        if (fromCargo is not null) return fromCargo;

        return WikiText.ParseModeStat(infobox.DefenseRow).Classic;
    }

    private static (double? Classic, double? Expert, double? Master) ResolveLife(
        IReadOnlyList<RawNpc> rows, RawNpc primary, InfoboxStats infobox)
    {
        // The rendered infobox reports the official total for multi-part bosses (Golem, Moon
        // Lord), where Cargo only exposes the individual parts.
        var (classic, expert, master) = infobox.Life();
        if (classic is > 0) return Monotonic(classic, expert, master);

        var fromCargo = WikiText.ParseModeStat(primary.LifeHtml);
        var (cc, ce, cm) = fromCargo;
        if (cc is > 0) return Monotonic(cc, ce, cm);

        // Last resort: sum the parts when no single authoritative total exists.
        var total = rows
            .Select(r => WikiText.ParseModeStat(r.LifeHtml).Classic)
            .Where(v => v is > 0)
            .Sum(v => v!.Value);

        return total > 0 ? (total, total, total) : (null, null, null);
    }

    /// <summary>Master Mode multiplies both HP and damage: a lower later mode means a parse artifact.</summary>
    private static (double? Classic, double? Expert, double? Master) Monotonic(
        double? classic, double? expert, double? master)
    {
        if (classic is null) return (classic, expert, master);

        var e = expert is { } ev && ev > classic ? ev : classic;
        var m = master is { } mv && mv > e ? mv : e;
        return (classic, e, m);
    }

    private static void AddSections(Boss boss, RawArticle article)
    {
        // Sections must keep their parent-child relationship (e.g. "Manual" and "Random" belong
        // under "Summoning and spawning"), otherwise subsections become top-level chapters and
        // the detail page's index reads like a random list.
        var parentLevels = new Stack<int>();
        var sort = 0;

        foreach (var section in article.Sections)
        {
            if (section.Body.Length < 40) continue;
            if (UninterestingHeadings.Contains(section.Heading)) continue;

            while (parentLevels.Count > 0 && parentLevels.Peek() >= section.Level)
                parentLevels.Pop();
            parentLevels.Push(section.Level);

            boss.Sections.Add(new BossSection
            {
                Heading = section.Heading,
                Level = parentLevels.Count,
                Body = section.Body,
                SortOrder = sort++
            });
        }
    }

    private static readonly HashSet<string> UninterestingHeadings = new(StringComparer.OrdinalIgnoreCase)
    {
        "Gallery", "See also", "References", "Tips", "Trivia", "History", "Contents"
    };

    private static void AddTips(Boss boss, RawArticle article)
    {
        var tips = FindSection(article, "Tips");
        if (tips is null) return;

        var sort = 0;
        foreach (var bullet in SplitBullets(tips.Body))
            boss.Tips.Add(new BossTip { Text = bullet, SortOrder = sort++ });
    }

    private static void AddTrivia(Boss boss, RawArticle article)
    {
        var trivia = FindSection(article, "Trivia");
        if (trivia is null) return;

        var sort = 0;
        foreach (var bullet in SplitBullets(trivia.Body))
            boss.Trivia.Add(new BossTrivia { Text = bullet, SortOrder = sort++ });
    }

    /// <summary>Finds a section by heading, falling back to its subsections' content.</summary>
    private static ArticleSection? FindSection(RawArticle article, string heading)
    {
        var direct = article.Sections.FirstOrDefault(s =>
            s.Heading.Equals(heading, StringComparison.OrdinalIgnoreCase));
        if (direct is not null) return direct;

        var index = article.Sections.ToList().FindIndex(s =>
            s.Heading.Contains(heading, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return null;

        var root = article.Sections[index];
        var body = new List<string> { root.Body };
        for (var i = index + 1; i < article.Sections.Count && article.Sections[i].Level > root.Level; i++)
            body.Add(article.Sections[i].Body);

        return new ArticleSection(root.Heading, root.Level, string.Join("\n", body));
    }

    /// <summary>Extracts the "Summoning" section prose (the "how to summon it" the UI shows).</summary>
    private static string? FindSummoning(RawArticle article)
    {
        // The wiki names this heading "Summoning", "Summoning and spawning", "Summoning & spawning"...
        var section = article.Sections.FirstOrDefault(s =>
            s.Heading.Contains("Summon", StringComparison.OrdinalIgnoreCase));
        if (section is null || section.Body.Length == 0) return null;

        // Include the subsections that explain the manual/random methods.
        var list = article.Sections.ToList();
        var index = list.IndexOf(section);
        var parts = new List<string> { section.Body };
        for (var i = index + 1; i < list.Count && list[i].Level > section.Level; i++)
            parts.Add($"{list[i].Heading}: {list[i].Body}");

        var text = string.Join("\n\n", parts.Where(p => p.Length > 0));
        return text.Length == 0 ? null : Truncate(text, 4000);
    }

    /// <summary>Splits a prose block into sentence-ish bullets, dropping wiki noise.</summary>
    private static IEnumerable<string> SplitBullets(string body)
    {
        var lines = body
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Length > 20)
            .ToList();

        if (lines.Count > 1) return lines.Select(TruncateBullet);

        return body
            .Split([". "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s.Length > 20)
            .Select(s => TruncateBullet(s.EndsWith('.') ? s : s + "."));
    }

    private static string TruncateBullet(string text) => Truncate(text.Trim(), 600);

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max].TrimEnd() + "…";

    private static string? NormalizeEnvironment(string? environment)
    {
        var decoded = WikiText.Decode(environment);
        if (decoded.Length == 0) return null;
        return decoded.Replace("+", " / ");
    }

    private static string? NormalizeItemType(string? raw)
    {
        var decoded = WikiText.Decode(raw);
        if (decoded.Length == 0) return null;
        return decoded.Trim('[', ']', '\'', ' ').Replace("'", "");
    }

    private static string? NormalizeQuantity(string? quantity)
    {
        var decoded = WikiText.StripHtml(quantity);
        return decoded.Equals("None", StringComparison.OrdinalIgnoreCase) || decoded.Length == 0 ? null : decoded;
    }

    private static string? StripStats(string? value)
    {
        var decoded = WikiText.StripHtml(value);
        return decoded.Equals("None", StringComparison.OrdinalIgnoreCase) ? null : decoded;
    }

    private static bool IsTruthy(string? value)
        => value is not null && value != "0" && !value.Equals("None", StringComparison.OrdinalIgnoreCase) &&
           !value.Equals("false", StringComparison.OrdinalIgnoreCase);

    /// <summary>Defense/damage cells occasionally carry a "-1" sentinel for "none".</summary>
    private static double? NonNegative(double? value) => value is { } v && v >= 0 ? v : null;

    /// <summary>
    /// Parses a numeric wiki cell and drops values the domain cannot represent. Cargo happily
    /// ships out-of-range markers (rarity -12/-13 for "Rainbow"/"Fiery Red", damage -1 for
    /// furniture) and a couple of prose cells ("0 (to enemies) 1 (to user)").
    /// </summary>
    private static int? InStatRange(string? value, int min, int max)
    {
        var number = WikiText.ExtractNumber(value);
        if (number is not { } parsed) return null;

        var rounded = (int)Math.Round(parsed);
        return rounded < min || rounded > max ? null : rounded;
    }

    private static int ProgressionIndex(string page)
    {
        var index = Progression.IndexOf(WikiText.Slugify(page));
        return index == int.MaxValue ? 10_000 : index;
    }

    private sealed record BossGroup(string PageName, List<RawNpc> Rows);
}
