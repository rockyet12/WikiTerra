# WikiTerra — Arquitectura y contratos

Wiki de Terraria (contenido vanilla) hecha con **Blazor Server (.NET 10) + MySQL/MariaDB**.
Datos reales extraídos de `terraria.wiki.gg` (API `action=query&prop=extracts`, `Special:CargoExport`)
y servidos desde MySQL. Idioma de la UI: **español**. Nombres de ítems/jefes: inglés oficial.

## Solución

```
Wiki-Terra/
  src/WikiTerra.Core      # Dominio puro, DTOs, interfaces, utilidades de texto y ranking. SIN EF, SIN IO.
  src/WikiTerra.Data      # EF Core + Pomelo (MariaDB), DbContext, repositorios, servicios, DI.
  src/WikiTerra.Web       # Blazor Server: páginas, componentes, CSS, JS, imágenes cacheadas.
  tools/WikiTerra.Importer# Consola: descarga de la wiki, parsea y llena MySQL + imágenes.
  tests/WikiTerra.Tests   # xUnit.
```

## Reglas de propiedad de archivos (CRÍTICO para no chocar)

- **Backend**: `src/WikiTerra.Data/**`, `tools/WikiTerra.Importer/**`, `src/WikiTerra.Core/**` (solo si falta algo),
  `src/WikiTerra.Web/Program.cs`, `src/WikiTerra.Web/appsettings*.json`, migraciones.
- **Frontend**: `src/WikiTerra.Web/Components/**`, `src/WikiTerra.Web/wwwroot/**` (salvo `wwwroot/media/**`),
  `src/WikiTerra.Web/Properties/**`. NO toca `Program.cs` (si necesita algo, lo pide).
- **Testing**: `tests/WikiTerra.Tests/**` y scripts de verificación. No modifica `src/` ni `tools/`.

## Contratos ya fijos (NO cambiar sin avisar)

### Core
- `WikiTerra.Core.Primitives`: `GameDifficulty { Journey, Classic, Expert, Master }`, `ContentTier`, `SearchEntityKind { Boss, Item, Enemy, Guide }`, `DropMode`.
- `WikiTerra.Core.Entities`: `Boss`, `BossSection`, `BossTip`, `BossTrivia`, `BossDrop`, `Item`, `Enemy`, `SearchEntry`, `ProgressBoard`, `ProgressEntry`.
- `WikiTerra.Core.Dtos`: `BossSummaryDto`, `BossDetailDto`, `BossSectionDto`, `BossDropDto`, `ItemDto`, `EnemyDto`, `SearchHitDto`, `SearchFilters`, `PagedResult<T>`, `ProgressEntryDto`, `ProgressBoardDto`, `ImportReportDto`.
- `WikiTerra.Core.Abstractions`: `IBossRepository`, `IItemRepository`, `IEnemyRepository`, `ISearchService`, `IProgressService`, `IWikiDataSource` (+ records `RawNpc`, `RawItem`, `RawDrop`, `RawArticle`, `ArticleSection`).
- `WikiTerra.Core.Domain.DefenseCalculator`: fórmula oficial `floor(attack - defense*f)`, mínimo 1; `f` = 0.5/0.75/1.0.
- `WikiTerra.Core.Domain.Progression`: orden canónico de jefes vanilla.
- `WikiTerra.Core.Text.WikiText`: `ParseModeStat` (2800/3640/4641), `StripHtml`, `ExtractImageFile`, `Slugify`, `ClassifyTier`.
- `WikiTerra.Core.Text.SearchScorer` / `SearchDocument`: ranking determinista del buscador.

### Data
- `WikiTerra.Data.WikiTerraDbContext` con tablas: `bosses`, `boss_sections`, `boss_tips`, `boss_trivia`,
  `boss_drops`, `items`, `enemies`, `search_entries`, `progress_boards`, `progress_entries`, `app_users`.

### Cuentas y sesión
- Entidad `AppUser` (`app_users`): email único normalizado, nombre visible, hash de contraseña
  (`PasswordHasher<AppUser>`), fechas UTC.
- `IUserService`: registro, verificación de credenciales y consulta por email/id. Devuelve DTOs.
- `ProgressBoard.UserId` nullable con FK a `app_users` e índice único (un tablero por cuenta).
  Las cuentas usan el token determinístico `user:{id}`; los anónimos siguen con la cookie
  `wikiterra_token`.
- `IProgressService.MergeAsync(sourceToken, targetToken)`: al iniciar sesión o registrarse, mueve
  las entradas del tablero anónimo al de la cuenta (idempotente) y borra el origen.
- Autenticación por cookie (`wikiterra_auth`) en `Program.cs`; endpoints form POST:
  `/auth/login`, `/auth/register` y `/auth/logout`. Las páginas de cuenta viven en
  `Components/Pages/AccountLogin.razor` y `AccountRegister.razor`.
  Password mínimo: 8 caracteres; errores por query `?error=invalid|exists|mismatch`.

### Recompensas
- `RewardCatalog` (`Core.Domain.Rewards`) define 7 logros derivados del progreso; no hay tablas
  nuevas. Reglas: solo cuentan los 18 slugs de `Progression`, `Deaths` nulo = 0, y el título del
  perfil es el logro desbloqueado de mayor orden.
- `IAchievementService.EvaluateAsync(token)` lee el board sin escribirlo y devuelve
  `RewardSummaryDto` (derrotados, total, muertes, completado, fecha y logros con progreso).
- `RewardsState` (Web, scoped) comparte el summary entre el menú y la página; `Progress.razor` lo
  invalida después de cada guardado. `RewardPanel` muestra la vitrina en `/progreso`.
- `GET /recompensas/tarjeta` (autorizado) genera una tarjeta SVG 1200x630 con nombre, título,
  `18/18`, muertes y fecha; si falta progreso responde 400.

### Traducción del contenido
- El importador trae la wiki en inglés; `--translate` (tras un import) o `--translate-only`
  (sin reimportar) traducen in-place resúmenes, invocación, secciones, tips, curiosidades,
  entornos, IA, dinero, precios, cantidades, títulos y tooltips.
- `Translated` y `TranslatedExtra` marcan cada fila para que el proceso sea reanudable y no
  retraduzca texto ya procesado. Los imports resetean esos flags en las filas que actualizan.
- Los nombres propios (jefes, ítems y enemigos) se protegen antes de traducir con Aho-Corasick
  (`ProperNameProtector`) y se restauran después; los nombres oficiales quedan en inglés.
- El cliente usa el endpoint de Chrome (`clients5.google.com`) con pacing, reintentos y corte si
  la IP queda bloqueada.
- Después de traducir se reconstruyen `search_entries` para que el buscador y los subtítulos
  queden en español.

## Servicios que Data debe registrar (la Web los inyecta por interfaz)

`builder.Services.AddWikiTerraData(connectionString)` (extensión en `src/WikiTerra.Data/DependencyInjection.cs`):
- `DbContextFactory` / `AddDbContext<WikiTerraDbContext>` con Pomelo (`MySqlServerVersion`) y
  `ServerVersion.AutoDetect` NO (usar versión explícita: MariaDB 13.1.2).
- `IBossRepository`, `IItemRepository`, `IEnemyRepository`, `ISearchService`, `IProgressService`,
  `IUserService`, `IAchievementService` → scoped.
- Registro de `IWikiDataSource` (HttpClient con User-Agent) para el importador.

Todos los métodos de repositorio son `async` con `CancellationToken`. Nunca devolver entidades EF:
mapear a DTOs.

## Base de datos local

- Host `localhost`, base `wiki_terra` (crear con un usuario propio; no versionar credenciales).
- Connection string en `appsettings.json` + `appsettings.Development.json` (este último no se
  versiona) o en la variable de entorno `ConnectionStrings__WikiTerra`:
  `Server=localhost;Port=3306;Database=wiki_terra;User Id=...;Password=...;`
- Migración inicial: `dotnet ef migrations add InitialCreate -p src/WikiTerra.Data -s tools/WikiTerra.Importer`
  (o proyecto que tenga el paquete `Microsoft.EntityFrameworkCore.Design`).

## Importador (tools/WikiTerra.Importer)

`dotnet run --project tools/WikiTerra.Importer -- [--limit-bosses N] [--limit-enemies N] [--limit-items N] [--skip-images]`

- Fuente: `IWikiDataSource` (impl. en Data) con:
  - Jefes/enemigos: `Special:CargoExport?tables=NPCs&fields=...&where=type HOLDS "Boss"&format=json`
  - Ítems: `Special:CargoExport?tables=Items&...`
  - Drops: `Special:CargoExport?tables=Drops&where=_pageName="X"&...`
  - Texto: `api.php?action=query&prop=extracts&explaintext=1&titles=X&format=json&formatversion=2&redirects=1`
  - Imágenes: `https://terraria.wiki.gg/wiki/Special:FilePath/<archivo>` → guardar en
    `src/WikiTerra.Web/wwwroot/media/<archivo>` (crear carpeta; si existe, no re-descargar).
- Secciones de artículo: parsear encabezados `== X ==` / `=== X ===` del extracto. Extraer `Tips` y `Trivia`
  como listas. `Summary` = párrafo introductorio. `Summoning` = sección "Summoning"/"Summoning and spawning".
- Idempotente: usar `Slug` como clave natural; upsert. Reconstruir `search_entries` al final.
- Escribir imágenes con nombre URL-safe (el frontend pide `/media/<file>` con `Uri.EscapeDataString` por segmento).
- La app Web usa rutas tipo `/media/...`; `UseStaticFiles`/`MapStaticAssets` ya sirve `wwwroot`.

## Medios (imágenes)

- Backend descarga y guarda en `wwwroot/media/` conservando el nombre original del archivo wiki.
- Frontend construye URL con un helper: `/media/` + `file` (escapado). Si `file` es null → placeholder.
- Nunca hotlinkear `terraria.wiki.gg` desde la UI: siempre cache local.

## UI (frontend)

- Estética Terraria moderna: oscuro cálido (piedra, musgo, oro, cobre, esmeralda), tipografía pixel
  para títulos (Google Fonts: `Press Start 2P` o similar) + sans legible para cuerpo. Nada de purple-indigo genérico.
- Páginas: Inicio (hero animado), Jefes (grid filtrable), Detalle de jefe (stats por dificultad,
  cómo invocarlo, estrategia, drops con imágenes, trivia, galería), Ítems (buscador + tabla), Enemigos,
  Calculadora de daño, Progreso (checklist), Buscador global.
- Buscador global: overlay con `Ctrl+K`, sugerencias en vivo, teclado (↑ ↓ Enter Esc), accesible (ARIA combobox).
- Imágenes interactivas: hover con zoom/tilt, lightbox en galería, sprites animados, tooltips en drops.
- Animaciones: CSS + GSAP (CDN) para hero, scroll reveals. Respetar `prefers-reduced-motion`.
- Responsive 320/768/1024/1440. Estados vacío/carga/error en todo.

## Convenciones

- Nullable + ImplicitUsings. Async con `CancellationToken`. Sin comentarios obvios.
- Sin atribución de IA en commits. No commit automático salvo pedido explícito.

## Verificación obligatoria antes de decir "listo"

```
dotnet build WikiTerra.sln
dotnet test tests/WikiTerra.Tests
dotnet run --project tools/WikiTerra.Importer -- --limit-bosses 3 --limit-enemies 20 --limit-items 100
dotnet run --project src/WikiTerra.Web   # smoke test HTTP 200 en /, /jefes, /items, /api-style endpoints
```
