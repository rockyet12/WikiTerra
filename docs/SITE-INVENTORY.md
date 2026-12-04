# WikiTerra — Inventario técnico del sitio

> Inventario del front-end Blazor Server y de su cadena de datos, generado leyendo el código.
> Todas las rutas son relativas a la raíz del repo. UI en español; nombres de contenido en inglés oficial.

## 1. Producto y stack

Wiki de Terraria (vanilla) en español: jefes, fichas, botín, curiosidades, ítems, enemigos,
calculadora de daño y checklist de progreso. Los datos se importan desde `terraria.wiki.gg` a
MySQL/MariaDB y las imágenes se cachean en `wwwroot/media`.

| Capa | Detalle | Archivo |
| --- | --- | --- |
| Runtime | .NET 10, Blazor Web App con `InteractiveServer` | `src/WikiTerra.Web/WikiTerra.Web.csproj` |
| Hosting | `AddRazorComponents().AddInteractiveServerComponents()` + `MapRazorComponents<App>().AddInteractiveServerRenderMode()` | `src/WikiTerra.Web/Program.cs` |
| Estáticos | `MapStaticAssets()` (no hay `UseStaticFiles()`) | `src/WikiTerra.Web/Program.cs` |
| Seguridad base | `UseHttpsRedirection()`, `UseAntiforgery()`, HSTS/ExceptionHandler fuera de Development | `src/WikiTerra.Web/Program.cs` |
| Errores HTTP | `UseStatusCodePagesWithReExecute("/not-found")` | `src/WikiTerra.Web/Program.cs` |
| Datos | EF Core + Pomelo, `MySqlServerVersion(10,11,0)`, retry 2, snake_case | `src/WikiTerra.Data/DependencyInjection.cs` |
| DB | `wiki_terra` en `localhost:3306`; credenciales locales de desarrollo | `src/WikiTerra.Web/appsettings.json` |
| URLs dev | `http://localhost:5142`, `https://localhost:7124` | `Properties/launchSettings.json` |
| Fuentes | Press Start 2P, Silkscreen, VT323, Inter | `Components/App.razor` |
| JS externo | GSAP 3.12.5 por CDN | `Components/App.razor` |

## 2. Rutas

`App.razor` monta `<Routes @rendermode="InteractiveServer" />`, por lo que todo el árbol es
interactivo. Las páginas interactivas repiten `@rendermode` de forma redundante; `Error` y
`NotFound` lo heredan.

| Ruta | Archivo | Propósito | Servicios / DTOs |
| --- | --- | --- | --- |
| `/` | `Pages/Home.razor` | Hero animado, contadores, 6 jefes destacados, roadmap, curiosidades, atajos | `IBossRepository`, `IItemRepository`, `IEnemyRepository`, `Progression`, `DifficultyState` |
| `/jefes` | `Pages/Bosses.razor` | Listado filtrable por fase, entorno, orden y nombre | `IBossRepository.GetSummariesAsync` |
| `/jefes/{Slug}` | `Pages/BossDetail.razor` | Ficha completa, stats por dificultad, invocación, tips, botín, trivia, galería, artículo y progreso | `IBossRepository.GetDetailAsync`, `IProgressService`, `DefenseCalculator` |
| `/items` | `Pages/Items.razor` | Tabla paginada con tipo, fase, stats, rareza y venta | `IItemRepository.SearchAsync/GetTypesAsync` |
| `/enemigos` | `Pages/Enemies.razor` | Grid paginado con entorno, tipos y stats; acepta `?q=` | `IEnemyRepository` |
| `/calculadora` | `Pages/DamageCalculator.razor` | Daño neto, absorbido, golpes, rango ±15% y tabla defensa↔daño | `DefenseCalculator` |
| `/progreso` | `Pages/Progress.razor` | Checklist de 18 jefes con derrotado, muertes, notas, % y reset | `IProgressService`, `IBossRepository` |
| `/cuenta/ingresar` | `Pages/AccountLogin.razor` | Login con form POST a `/auth/login` | — |
| `/cuenta/registrar` | `Pages/AccountRegister.razor` | Registro con form POST a `/auth/register` | — |
| `/Error` | `Pages/Error.razor` | Error de servidor con request id | `HttpContext` |
| `/not-found` | `Pages/NotFound.razor` | 404 re-ejecutado | — |

No existen `/items/{id}`, `/enemigos/{slug}`, `/guias`, `/api/*` ni `/buscar`. Solo `?q=` se
persiste en la URL (ítems y enemigos).

## 3. Layout y navegación

`Components/Layout/MainLayout.razor` envuelve todo en dos cascadas: `SearchOverlay` y
`DifficultyState`.

```
MainLayout
├── header.site-header (sticky)
│   ├── brand → /
│   ├── nav.site-nav → NavMenu (desktop)
│   └── actions: DifficultyTabs (≥1180px) · buscador · hamburguesa (<1024px)
├── #mobile-nav (panel con NavMenu Mobile + DifficultyTabs)
├── main#main-content → @Body
├── footer.site-footer
├── GlobalSearch (@bind-Open)
└── #blazor-error-ui
```

- `MainLayout.OnAfterRenderAsync`: importa `./js/site.js`, lee `wikiterra_difficulty` de
  `localStorage` y aplica la dificultad después del primer paint.
- `NavMenu`: 6 ítems fijos (`Inicio`, `Jefes`, `Ítems`, `Enemigos`, `Calculadora`, `Progreso`) y,
  desde las cuentas, un bloque `AuthorizeView` con "Ingresar" o nombre + "Salir".
- `GlobalSearch`: overlay `role="dialog"`, combobox ARIA completo, `Ctrl/Cmd+K`, `/`, flechas,
  Enter y Esc; estados de sugerencias, carga, sin resultados y servicio caído.
- `Lightbox`: visor creado por JS con `role="dialog"`, foco atrapado y cierre con Esc.
- `ReconnectModal`: diálogo nativo de la plantilla de Blazor, con textos en inglés.

## 4. Componentes compartidos

| Componente | Qué hace | Parámetros principales |
| --- | --- | --- |
| `Icon` | ~40 iconos SVG inline | `Name`, `Size`, `StrokeWidth`, `Class` |
| `BossCard` | Tarjeta enlazada a `/jefes/{slug}` con tier, posición, sprite y stats | `Summary`, `Difficulty`, `ProgressionIndex`, `ShowProgressBadge`, `RevealDelay` |
| `StatPanel` | Stats del jefe por dificultad, inmunidades y dinero | `Difficulty`, `Life`, `Damage`, `Defense`, breakdowns, `Highlight` |
| `LootGrid` | Botín Normal/Expert/Master con tabs accesibles y tooltips | `Drops`, `InitialMode` |
| `Lightbox` | Envoltorio clicable que abre el visor JS | `ImageSrc`, `Caption`, `Alt`, `ChildContent` |
| `EmptyState` | Estado vacío/error con acciones | `Icon`, `Title`, `Message`, `ChildContent` |
| `Skeleton` | Placeholder de carga | `Lines`, `LineHeight`, `Height` |
| `DifficultyTabs` | Selector Classic/Expert/Master (+Journey) | `Value`, `ValueChanged`, `OnChange`, `Compact`, `ShowJourney` |
| `GlobalSearch` | Overlay de búsqueda | `Open`, `OpenChanged` |
| `SearchOverlay` | Puente `Func<Task>? Open` entre páginas y overlay | — |
| `DifficultyState` | Estado de dificultad por circuito y persistencia | `StorageKey = "wikiterra_difficulty"`, `Value`, `Changed` |
| `DisplayText` | Formato es-ES (tiers, rarezas, números, fechas) | — |
| `MediaUrl` | URLs `/media/...` y placeholders | — |
| `SafeServices` | `TryGet<T>()` tolerante a servicios ausentes | — |
| `ProgressOwner` | Resuelve el token de progreso: `user:{id}` o cookie anónima | — |

## 5. Páginas y estados

- **Inicio**: hero con canvas, parallax y contadores; 6 jefes del orden canónico; roadmap de 18
  slugs; curiosidades desde `Trivia`; 4 atajos; contadores globales. Estados: skeletons, error sin
  reintento (`LoadFailed`) y vacío. El guard `loaded` impide recargar tras un fallo.
- **Jefes**: filtros en memoria (fase, entorno, orden, texto); orden por vida/daño según la
  dificultad; badges de posición; skeletons, error con reintento y vacío.
- **Detalle**: hero, stats, invocación, estrategia, botín, curiosidades, galería, artículo y TOC;
  botón de derrotado con `role="status"`; preserva muertes/notas al togglear. Carga, error,
  no encontrado y progreso opcional.
- **Ítems**: búsqueda con debounce y `CancellationTokenSource`; tabla, lightbox y paginación;
  skeletons, error, vacío y datos.
- **Enemigos**: filtros y switch "incluir jefes", grid de tarjetas, paginación; acepta `?q=`.
- **Calculadora**: inputs sincronizados con la dificultad global, resultados en `aria-live` y tabla
  de 17 niveles de defensa; sin estados de carga.
- **Progreso**: resumen con %, barra, muertes, token (solo anónimo) y recarga; checklist de 18
  pasos con derrotado, muertes y notas; confirmación de reset; skeletons y errores de carga/guardado.
- **Cuenta**: formularios HTML planos con `<AntiforgeryToken />`; errores por query
  (`?error=1`, `invalid`, `exists`, `mismatch`); link cruzado login/registro.

## 6. Persistencia actual

- **Cuentas**: `app_users` (`Id`, `Email` único normalizado, `DisplayName`, `PasswordHash`,
  `CreatedAtUtc`, `LastLoginAtUtc`). Servicio `IUserService` + `UserService` con
  `PasswordHasher<AppUser>`.
- **Progreso**: `progress_boards` (`Token` único, `UserId` nullable único con FK a `app_users`) y
  `progress_entries` (`ProgressBoardId`, `BossSlug`, `Defeated`, `Deaths`, `Notes`, único por
  board+slug).
- **Autenticado**: token determinístico `user:{id}`. **Anónimo**: cookie `wikiterra_token`
  generada por `getOrCreateToken()` (32 hex, 400 días, `SameSite=Lax`).
- **Login/registro**: cookie `wikiterra_auth`; `MergeAsync` mueve el progreso anónimo a
  `user:{id}` y borra la cookie anónima. Endpoints `POST /auth/login`, `/auth/register`,
  `/auth/logout`.
- `ProgressService` sigue aceptando un `string token`; `LoadBoardAsync` asocia `UserId` cuando el
  token es `user:*`. `GetOrCreateAsync` crea el board si no existe.
- `ProgressBoardDto` conserva `Token`, `DisplayName`, `UpdatedAtUtc` y `Entries`.

## 7. Servicios y flujo de datos

DI (`AddWikiTerraData`): `IDbContextFactory<WikiTerraDbContext>` + scoped
`IBossRepository`, `IItemRepository`, `IEnemyRepository`, `ISearchService`, `IProgressService`,
`IUserService` + `HttpClient` para `IWikiDataSource` (solo importador).

Las páginas resuelven por `Services.TryGet<T>()` y tratan `null` como "servicio no disponible".

```
terraria.wiki.gg → WikiHttpDataSource → InfoboxParser/WikiText → Importer → MySQL
MySQL → WikiTerraDbContext → repositorios/progreso/búsqueda → DTOs → Blazor Server
```

- `SearchService`: prefiltra por `LIKE` y ordena con `SearchScorer`; `SuggestAsync` ordena en
  memoria sin `Take` SQL.
- `IWikiDataSource` usa CargoExport, `api.php?prop=extracts` y `Special:FilePath`.
- Importador idempotente por `Slug`, reconstruye `search_entries` y cachea imágenes en
  `wwwroot/media` (796 archivos, gitignored).

## 8. JavaScript

`wwwroot/js/site.js` (módulo ES):

- Cookies: `getCookie`, `setCookie`, `getOrCreateToken`.
- `localStorage`: `getLocal`, `setLocal`, `readDifficulty`, `writeDifficulty`.
- Animación/UX: `initReveal`, `refreshAnimations`, `initTilt`, `initHero`, `initCounters`,
  `initHeroDust`.
- Visor: `openLightbox`, `closeLightbox`, `focusElement`, `scrollToTop`.
- Bootstrap `initSite()` y API `window.wikiterra`.

`wwwroot/js/search.js`: `registerSearchShortcut`, `unregisterSearchShortcut`,
`focusSearchInput`, `scrollOptionIntoView`, `lockBodyScroll`, `openOverlay`, `closeOverlay`.
Atajos: `Ctrl/Cmd+K`, `/`, flechas, Enter, Esc; tabs de botín con flechas/Home/End.

## 9. CSS / design system

Tokens en `wwwroot/app.css`: fondos `#14100e`–`#2c2320`; oro `#e8b04b`, cobre `#c8734a`,
esmeralda `#57c98b`, crimson `#c0392b`; textos `#f2e9dd`/`#a89a8c`/`#86776b`; tipografías
`Press Start 2P`, `Silkscreen`, `VT323`, `Inter`; radios 4/8/14/22; header 68px; container 1240px.

Componentes utilitarios: `.btn`, `.panel`, `.badge`, `.tier-*`, `.chip`, `.rarity-*`, `.field`,
`.input`, `.select`, `.tabs`, `.table.data`, `.pager`, `.alert`, `.bar`, `.pill`, `.page-head`,
`.container`, `.section`, `.grid`, `.lb*` y las clases nuevas `.account*`. `prefers-reduced-motion`
desactiva animaciones y revela `[data-reveal]`.

## 10. Accesibilidad y responsive

Bien resuelto: `lang="es"`, skip link, foco al `h1` con `FocusOnNavigate`, `:focus-visible`,
objetivos de 44px, `aria-live`/`role="status"`/`role="alert"`, `aria-busy`, combobox y listbox
completos, tabs de botín con teclado, `progressbar` con valores, iconos `aria-hidden`, tablas con
`caption.sr-only`, paginación con `aria-current`, reduced motion y fallback `no-js`.
Breakpoints reales: 359, 380, 420, 480, 560, 640, 680, 700, 768, 800, 860, 900, 980, 1024, 1180;
landscape y alturas 520/560. No hay breakpoint explícito de 1440 (el container corta en 1240).

Hallazgos:

1. `DifficultyTabs` usa `role="tablist"`/`tab` sin `aria-controls`, `tabpanel` ni roving tabindex.
2. Targets compactos de 32–40px (tabs y paginador) por debajo de 44px.
3. Rareza y tipo se ocultan en `≤420px`, dejando solo color/estrella.
4. La dificultad global del header desaparece entre 561px y 1179px.
5. `ReconnectModal` está en inglés.
6. Lightbox sin `inert`/`aria-hidden` en el fondo y con foco forzado a un único botón.
7. `Error.razor` llama `JS.InvokeVoidAsync` sin `await` en un método `void`.
8. Los avisos inline no mueven el foco.
9. Primer paint con dificultad `Classic` antes de leer `localStorage`.
10. `--text-dim` sobre `--bg-2` ronda 3.6:1 en textos pequeños.

## 11. Gaps y riesgos

- **Datos de progreso**: `BossDetail` ya no borra muertes/notas al togglear; quedan pendientes
  export/import y limpieza de boards anónimos (`GetOrCreateAsync` escribe en cada lectura).
- **Token anónimo**: no se valida ni se firma; `varchar(80)` puede desbordar con valores
  manipulados; no hay rate limiting.
- **Búsqueda**: `SuggestAsync` carga todos los títulos que contienen el prefijo antes de cortar;
  `SearchAsync` hace una consulta por término y limita a 400 candidatos.
- **Migraciones**: las migraciones `InitialCreate` y `WidenTextColumns` fueron generadas antes de
  adoptar snake_case; el snapshot y el esquema real sí son snake_case. Crear una base desde cero
  con `dotnet ef database update` requiere revisar/regenerar esa cadena.
- **Estáticos**: `MapStaticAssets()` sin `UseStaticFiles()` y `wwwroot/media` llenado en runtime;
  verificar el manifiesto tras importar.
- **Credenciales locales de desarrollo** en appsettings; en producción usar
  `ConnectionStrings__WikiTerra` y no versionar secretos.
- **URL**: solo `?q=` se persiste; filtros, orden y página se pierden al recargar.
- **Duplicación**: `RefreshAnimationsAsync`, resolución de token, `TitleFromSlug`, `PageWindow`
  y el patrón de `CancellationTokenSource`.
- **Home**: error sin reintento y roadmap con tier fijo `PreHardmode` si falla la carga.
- **API sin uso**: `GetSummaryAsync`, `GetSlugsAsync`, `GetAsync`, `GetDefeatedCountAsync`,
  `LoadResult<T>`, `PlayerPlaceholder`.
- **SEO**: sin Open Graph, canonical, `robots.txt` ni sitemap; no hay detalle de ítem/enemigo.
- **Errores**: varias páginas muestran `ex.Message` al usuario (posible filtración de infraestructura).

## Apéndice — mapa de la Web

```
src/WikiTerra.Web/
├── Program.cs                  DI, cookie auth, endpoints /auth/*
├── appsettings(.Development).json
├── Properties/launchSettings.json
├── Components/
│   ├── App.razor · Routes.razor · _Imports.razor
│   ├── Layout/                 MainLayout, NavMenu, ReconnectModal (+css/js)
│   ├── Pages/                  Home, Bosses, BossDetail, Items, Enemies,
│   │                           DamageCalculator, Progress, AccountLogin,
│   │                           AccountRegister, Error, NotFound (+css)
│   └── Shared/                 Icon, BossCard, StatPanel, LootGrid, Lightbox,
│                               EmptyState, Skeleton, DifficultyTabs, GlobalSearch (+css),
│                               DisplayText, MediaUrl, DifficultyState, SearchOverlay,
│                               SafeServices, ProgressOwner
└── wwwroot/
    ├── app.css · favicon.png
    ├── img/                    3 placeholders SVG
    ├── js/                     site.js, search.js
    └── media/                  imágenes cacheadas (gitignored)
```
