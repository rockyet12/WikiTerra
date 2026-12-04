# WikiTerra

Wiki de Terraria (contenido vanilla) en español: jefes, cómo derrotarlos, botín, datos curiosos,
ítems, enemigos, calculadora de daño y checklist de progreso. Blazor Server (.NET 10) + MySQL/MariaDB.
Los datos se extraen de [terraria.wiki.gg](https://terraria.wiki.gg) mediante su API y las imágenes se
cachean localmente.

## Requisitos

- .NET SDK 10
- MariaDB/MySQL en `localhost:3306` con base `wiki_terra` creada
- `dotnet-ef` (herramienta global) para migraciones

```sql
CREATE DATABASE IF NOT EXISTS wiki_terra CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
```

## Puesta en marcha

```bash
dotnet build WikiTerra.slnx
dotnet ef database update -p src/WikiTerra.Data -s tools/WikiTerra.Importer
dotnet run --project tools/WikiTerra.Importer            # import completo (descarga imágenes)
dotnet run --project src/WikiTerra.Web                   # http://localhost:5xxx
```

La cadena de conexión se toma de `appsettings.Development.json` (no versionado) o de la variable
`ConnectionStrings__WikiTerra`. Para producción:

```bash
export ConnectionStrings__WikiTerra="Server=...;Database=wiki_terra;User Id=...;Password=...;"
```

El contenido de la wiki llega en inglés. Para traducirlo al español (proceso reanudable, conserva
los nombres oficiales de jefes/ítems/enemigos):

```bash
dotnet run --project tools/WikiTerra.Importer -- --translate-only
```

Un import completo puede traducir al final agregando `--translate`. Si se reimporta sin traducir,
las filas actualizadas vuelven a quedar en inglés hasta la próxima pasada de traducción.

Import acotado (rápido, para desarrollo):

```bash
dotnet run --project tools/WikiTerra.Importer -- --limit-bosses 6 --limit-enemies 40 --limit-items 300
```

## Estructura

| Proyecto | Rol |
| --- | --- |
| `src/WikiTerra.Core` | Dominio puro: entidades, DTOs, interfaces, parseo de la wiki, ranking de búsqueda, calculadora de daño |
| `src/WikiTerra.Data` | EF Core + Pomelo (MariaDB), repositorios, servicios, fuente HTTP de la wiki |
| `src/WikiTerra.Web` | Blazor Server: páginas, componentes, estilos y medios |
| `tools/WikiTerra.Importer` | Importador idempotente desde la wiki a MySQL |
| `tests/WikiTerra.Tests` | xUnit: pruebas unitarias e integración |

Detalle de contratos y convenciones en [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Tests

```bash
dotnet test tests/WikiTerra.Tests
```

## Aviso

Proyecto de fan, sin afiliación con Re-Logic. Terraria y sus assets pertenecen a sus autores;
los datos e imágenes provienen de la wiki comunitaria de Terraria.
