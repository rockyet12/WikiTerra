# WikiTerra.Tests

xUnit (net10.0) sobre `WikiTerra.Core` + `WikiTerra.Data`. Dos capas:

| Carpeta | Tipo | Depende de | Traits |
|---|---|---|---|
| `Unit/` | Dominio puro (sin IO) | nada | — |
| `Integration/` | BD real, media, HTTP | MariaDB `wiki_terra`, backend, servidor | `Integration`, `Media`, `Smoke` |

## Cómo correr

```bash
# Todo (los tests de integración se auto-omiten si la BD/backend no están listos)
dotnet test tests/WikiTerra.Tests --logger "console;verbosity=normal"

# Solo dominio (rápido, sin BD)
dotnet test tests/WikiTerra.Tests --filter "Category!=Integration&Category!=Media&Category!=Smoke"

# Solo integración de BD
dotnet test tests/WikiTerra.Tests --filter "Category=Integration"

# Solo humo HTTP (requiere un servidor ya escuchando)
WIKITERRA_BASE_URL=http://localhost:5199 dotnet test tests/WikiTerra.Tests --filter "Category=Smoke"

# Verificación completa reproducible: build + tests + arranque web + curl + suite de humo
./tests/verify.sh
```

`tests/verify.sh` acepta `--unit` (solo dominio), `--no-smoke` (sin arrancar la web) y `--keep`.
Siempre mata el servidor y libera el puerto al salir (trap `EXIT`), y devuelve 0/1.

## Variables de entorno

| Variable | Default | Uso |
|---|---|---|
| `WIKITERRA_TEST_DB` | `Server=localhost;Port=3306;Database=wiki_terra;User Id=root;Password=root;` | conexión de los tests de integración |
| `WIKITERRA_MEDIA_DIR` | `src/WikiTerra.Web/wwwroot/media` | caché de imágenes |
| `WIKITERRA_BASE_URL` | *(sin definir)* | si falta, la suite `Smoke` se omite |
| `WIKITERRA_PORT` | `5199` | puerto que usa `verify.sh` |

## Por qué la integración se omite en vez de fallar

`Integration/IntegrationEnvironment.cs` sondea el entorno una sola vez (`Lazy<>`): conexión a
MariaDB → tablas requeridas → `AddWikiTerraData(...)` localizado por reflexión en
`WikiTerra.Data` → resolución de `IBossRepository`, `IItemRepository`, `IEnemyRepository`,
`ISearchService` e `IProgressService` desde un `ServiceProvider` real.

Los atributos `[IntegrationFact]`, `[IntegrationTheory]`, `[MediaFact]`, `[SmokeFact]` y
`[SmokeTheory]` son `FactAttribute`/`TheoryAttribute` que rellenan `Skip` con el motivo
concreto encontrado ("faltan tablas", "servicios no registrados", …). Así:

* la suite es verde en una máquina sin BD (con N omisiones explicadas, nunca silenciosas);
* se activa sola en cuanto el backend y el import están listos, sin tocar el código de test.

Para diagnosticar por qué está omitida, mira el mensaje `Skipped … ` del `dotnet test` o
`IntegrationEnvironment.Detail`.

## Bugs de producción encontrados (tests dejados como evidencia)

Los tests marcados `[Fact(Skip = "BUG …")]` documentan comportamiento incorrecto en `src/`.
No se arregla el código de producción desde aquí; el Skip deja la suite verde sin ocultar
el problema y el test queda listo para quitar el `Skip` cuando se arregle.

1. `src/WikiTerra.Core/Text/WikiText.cs` → `ClassifyTier`: la comprobación de `"hardmode"`
   no está anclada, así que un resumen que dice **"pre-Hardmode"** se clasifica como
   `Hardmode`. Test: `WikiTextTests.ClassifyTier_PreHardmodeMention_ShouldStayPreHardmode`.
   Impacto: filtros/navegación por tier mal etiquetados para todos los jefes pre-Hardmode
   cuyo texto introductorio mencione la palabra.
2. `src/WikiTerra.Core/Text/SearchScorer.cs` → `Score`: con la lista de términos vacía, el
   bonus de frase completa se aplica igual (`title.Contains("")` siempre es cierto) y
   devuelve 25 en vez de 0. Inalcanzable desde `Rank` (que corta antes), pero latente si
   se llama a `Score` directamente. Test: `SearchScorerTests.Score_WithNoTerms_ReturnsZero_Expected`.

## Cobertura por contrato

* `Domain/DefenseCalculator` — `DefenseCalculatorTests`: factor por dificultad (0.5/0.5/0.75/1.0),
  `floor` (no `round`), mínimo 1, `Absorbed`, `HitsSurvived`, `RandomizedDamage` (±15%,
  `MidpointRounding.AwayFromZero`), entradas negativas → `ArgumentOutOfRangeException`,
  monotonía de la defensa, casos anclados a datos reales (EoC 15/30/45 vs 12 defensa).
* `Text/WikiText` — `WikiTextTests`: `ParseModeStat` (3/2/1 valores, null, HTML con spans,
  entidades, separadores de miles, decimales), `StripHtml` (`<br/>`/`<br />`/`<br>`,
  `&quot;`, `&nbsp;`, anidamiento), `ExtractImageFile` (`[[File:…|caption|link=]]`,
  `[[Image:…]]`, entidades, nombre suelto), `Slugify` (acentos, apóstrofos recto y
  tipográfico, paréntesis, emoji, idempotencia), `ClassifyTier` (Lunar Events, Frost Moon,
  Hardmode, PreHardmode).
* `Text/SearchScorer` — `SearchScorerTests`: exacto > parcial, todos los términos
  obligatorios, bonus de frase, orden determinista e independiente del orden de entrada,
  desempate alfabético, filtro por `Kind`, límite (y qué documentos sobreviven al límite),
  query vacía/solo puntuación → vacío, normalización de acentos, slug y subtítulo buscables.
* `Domain/Progression` — `ProgressionTests`: índice canónico de los 18 jefes, slug
  desconocido/null → `int.MaxValue`, sin duplicados, todos ya `Slugify`-ados, orden total
  y estable, desconocidos al final.
* `Dtos` — `DtoTests`: `LifeFor`/`DamageFor` por dificultad, `PagedResult.TotalPages`,
  `HasPrevious`/`HasNext`, valores numéricos de los enums (persistidos en BD).
* `Data/Wiki/InfoboxParser` — `InfoboxParserTests`: lectura de la tabla renderizada del wiki
  (`Max Life`, `Damage`, `Defense`, `KB Resist`, `Coins`), primera fila por etiqueta, etiqueta
  insensible a mayúsculas, recorte a 160 caracteres, y `InfoboxStats.Life()` con filas
  `(total)` de jefes multi-parte (Moon Lord 145000/217500/277311), filas Cargo (trío inicial)
  y 0/1/2/3 números. Es la fuente autoritativa de la vida por dificultad, así que un cambio
  aquí rompe la verificación de datos reales (2800/3640/4641) sin tocar la BD.
* `Data/Wiki/WikiHttpDataSource` — `WikiDataSourceTests`: parseo de los payloads JSON del wiki
  con un `HttpMessageHandler` falso (sin red ni BD) — secciones de `prop=extracts` con su
  nivel e intro, eliminación de `[n]` y de los encabezados dentro del cuerpo, secciones
  vacías descartadas, página ausente/error HTTP → artículo vacío, `parse&section=0` → HTML,
  mapeo de columnas de Cargo Items/NPCs/Drops (incluido *skip* de filas sin nombre/item,
  flags `expert`/`master`), decodificación de entidades y descarte de cuerpos no-JSON y de
  respuestas 404 sin reintentos.
* `Data/DependencyInjection` — `DependencyInjectionTests`: `AddWikiTerraData` registra los
  cinco servicios detrás de su interfaz, `IWikiDataSource`, ámbito *scoped* (dos scopes no
  comparten instancia), misma instancia dentro de un scope, y cadena de conexión vacía →
  `ArgumentException`. Es el contrato que la Web inyecta y que la suite de integración
  localiza por reflexión.
* `Integration/DatabaseContentTests`: filas mínimas (bosses ≥ 25, items > 5000,
  enemies > 300, search_entries > 5000), imágenes no nulas, vida en las tres dificultades,
  coherencia Master ≥ Expert ≥ Classic, slugs únicos y bien formados, `sort_order` único,
  Eye of Cthulhu con stats reales (2800/3640/4641, defensa 12, 15/30/45), drops, trivia,
  secciones y tips, ítems/enemigos/búsqueda poblados.
* `Integration/DataQualityTests`: slug = `Slugify(name)`, todos los jefes canónicos
  presentes, vida > 0, extensiones de imagen válidas, distribución de tiers, rangos de
  daño/defensa/rareza, bodies de búsqueda no vacíos.
* `Integration/RepositoryIntegrationTests`: contratos de los cinco servicios contra la BD
  real — orden de `GetSummariesAsync`, `GetDetailAsync("eye-of-cthulhu")` completo con
  `LifeClassic == 2800`, paginación de ítems sin solapes, filtros por tipo/hardmode,
  búsqueda con Boss en el top, y ciclo de vida completo de `IProgressService`
  (`SetBoss`/`SetDeaths`/`GetDefeatedCount`/`Reset` idempotentes, tokens aislados,
  limpieza en `finally`).
* `Integration/MediaAssetTests`: ≥ 100 imágenes, imágenes clave por nombre, Eye of Cthulhu
  presente, toda `bosses.image_file` existe en disco, ningún archivo de 0 bytes.
* `Integration/HttpSmokeTests`: 200 + `text/html` en `/`, `/jefes`, `/jefes/eye-of-cthulhu`,
  `/items`, `/enemigos`, `/calculadora`, `/progreso`; el detalle contiene el nombre y
  2800/3640/4641; `/jefes` lista varios jefes; `/media/<archivo>` responde 200 con
  `image/*`; todas las rutas de detalle enlazadas responden 200; 404 en ruta inexistente;
  ninguna página hotlinkea `terraria.wiki.gg`.
