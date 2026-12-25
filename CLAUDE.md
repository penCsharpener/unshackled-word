# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Free (no copyright/licence strings) Bible study data in German, Greek and Hebrew. Open-licence sources are imported into Postgres, exposed through a Web API, and used to tag/improve the Elberfelder 1871 translation (AI-tagged against STEP Bible data). See `README.md` for the roadmap and full setup.

## Direction and decisions

- **Licence:** the app and all data created with it are CC0. STEP Bible data is downloaded on the fly, never redistributed or modified; it only informs the Elb1871 revision, study tools and mappings.
- **Translations:** Elb1871 (unrevised) is the base text; other versions are verse variants per literalness level on top of it (roadmap 0011), chosen in the reader's version menu. Details (revision levels, audit, seed): [docs/claude/decisions-features.md](docs/claude/decisions-features.md).
- **Access:** read-only study tools are public; every write requires login (maintainer writes: `Admin`/`Maintainer`). Data quality and seed export are maintainer-only. So is the agent prompt example export from a confirmed verse (Wartung, tab "KI-Beispiele"). Admins manage users, roles and deactivation and read the append-only admin log from the admin-only gear menu in the header (roadmap 0020). Anonymous callers can be rate-limited per IP via `RateLimiting:Enabled` (roadmap 0015); logged-in users never are. MCP read tools are public; `submit_mapping_proposal` needs a maintainer-issued `propose` API token (roadmap 0016).
- **Deployment:** target is `docker compose`; there is no seed container (roadmap 0031). After the migration the first registered account (Admin) runs "Ersteinrichtung" (`/edit/setup`) once; the same catalog runs from the SeedDb CLI. Only the mapping seed may be updated afterwards. The vocab seed never runs at startup: it is imported only from the maintainer menu "Importe" (`/edit/imports`). The official repo ships a rolling seed for mappings and the Elb1871 revision; self-hosters may keep their own data.
- **Versioning:** one version for API and frontend, `<Version>` in `Directory.Build.props` and `version` in `src/UnshackledWord.Web/package.json` (`VersionSyncTests` fails if they differ; the frontend shows it as hover tip on the title, API at `api/auth/version`). Starting at 0.5.0. Every roadmap bumps the minor version (and resets the build number); every other change bumps the build number (0.5.1, 0.5.2, …).
- **Scale:** expected to stay small.
- **Backend:** .NET 11, FastEndpoints, Serilog, FluentValidation, Postgres 18+, Dapper only. EF Core (old BibleTagger) is obsolete. Raw SQL follows the project's SQL-formatting skill for raw string literals.
- **Frontend (new, replaces Astro/Svelte/Next.js/Blazor experiments, which are reference for functionality only; the Bible chapter picker design is worth porting):** React 19+ SPA, TypeScript 7+, Vite 8 (Rolldown), Tailwind v4, Bun 1.4+, Biome. Clean modern layout, light/dark mode, mobile through 4k. UI in German and English via i18n.
- **Frontend conventions:** develop only inside Docker containers (no host `node_modules`). Use design tokens only, no hardcoded colors/spacing/font sizes. Check `Components.md` (repo root) before building and register every new component there. Propose new components in chat first; prefer a prop/variant over a new component. Never add a dependency without asking. Interactive state (selection, hover, editing, drafts) must re-render only the component that shows it: keep it in the smallest owning component or pass each child only its own slice, never hold per-item state at page level, memoize list items (`React.memo`, stable callbacks, `useMemo`), and add a render-count test for new interactive lists. Run type check and lint before finishing. Planned: Biome rules against arbitrary Tailwind values, inline styles and raw `<button>`, plus a CI script scanning for banned patterns and duplicate component names.
- Further per-feature decisions (editing model, priorities, object storage, notes, TSK, similar verses, LXX, grammar search, grammar forms, vocab roots, personal AI keys): [docs/claude/decisions-features.md](docs/claude/decisions-features.md).

## Commands

.NET 11 solution (`UnshackledWord.slnx`); the `.ps1` scripts in the root are thin `dotnet run/watch` wrappers.

```sh
dotnet run --project src/UnshackledWord.Tooling.Postgres.Migration   # 1. schema (run-db-migration.ps1)
dotnet run --project src/UnshackledWord.Tooling.SeedDb               # 2. download + import data (run-db-setup.ps1); downloads cached in ./temp
dotnet watch run --project src/UnshackledWord.Tooling.WebApi         # 3. API (run-api.ps1)
dotnet build UnshackledWord.slnx
dotnet test                                                          # tests use Microsoft Testing Platform (see tests/Directory.Build.props)
dotnet test tests/UnshackledWord.Domain.Tests                        # single project (this SDK rejects `dotnet test --project`)
dotnet run --project tests/UnshackledWord.Domain.Tests -- --filter-method "*Name*"   # single test: test projects are MTP executables, filters go after `--`
```

Full command list, frontend Docker commands (`docker compose run --rm --no-deps unshackledword.web bun run check`), old frontends, EF migrations and the Bruno collection: [docs/claude/commands.md](docs/claude/commands.md).

## Architecture

Layered projects under `src/`:

- `Domain` – models (`Dbo/`, `Dbo/Step/`, `BibleStructure/`, `Grammar/`, `Dto/`, `Settings/`). `Domain.WebApi` – request/response contracts shared by API and BibleTagger client, grouped per feature.
- `Application` – abstractions (repository/importer interfaces, `Abstractions/Step`), repositories interfaces, `Features/` (e.g. Backup).
- `Infrastructure` – repository implementations and services. `Persistence.Postgres` – Npgsql/connection setup.
- `Tooling.Postgres.Migration` – runs the numbered raw SQL in `scripts/` (`0001_…sql` etc.) to create schema/tables; add new schema changes as a new numbered script.
- `Tooling.WebApi` – FastEndpoints API (route prefix `api`, camelCase JSON, nulls omitted); one endpoint folder per feature under `Endpoints/` (BibleTagger, Elberfelder, MetaBible). Swagger/OpenAPI enabled in Development with open CORS.
- `Tooling.BibleTagger` – Blazor app (with ASP.NET Identity account pages) that talks to the Web API (`UNSHACKLEDWORD_APIURL`) and has its own EF Core `Data/Migrations`.

- Condensed: scripture references (`Domain/Models/BibleStructure/References/`), `Tooling.SeedDb` CLI over `SeedCatalog`, `Infrastructure/Seed`; per-roadmap feature layout (agent mapping, vocab, notes, TSK, Greek editions, verse similarity, LXX, grammar search, grammar forms, vocab roots, personal AI keys, seed setup): [docs/claude/architecture.md](docs/claude/architecture.md).

Tests in `tests/` mirror the layers (Application, Domain, Infrastructure, Persistence.Sqlite, SeedDb); `TestTooling` holds shared helpers.

## Configuration conventions

- Package versions are centralized in `Directory.Packages.props`; shared build settings (net11.0, nullable, implicit usings) in `Directory.Build.props`, which optionally imports a git-ignored `Directory.Build.local.props`.
- Every executable project has a `partial class Program` with `static partial void AddLocalSecrets(...)`. Implement it in a git-ignored `Program.local.cs` (any `*.local.cs` is ignored) to load an out-of-repo secrets JSON (connection string `ConnectionStrings:PostgresConnection`, and for SeedDb absolute `AppSettings:DatabaseSeeding:SolutionTempPath` / `SolutionAssetsPath`). In Docker, config comes from env vars prefixed `UNSHACKLEDWORD_` (double underscore for nesting).
- `.editorconfig`: LF line endings, 4-space C#.

## Index of detail files

- [docs/claude/decisions-features.md](docs/claude/decisions-features.md): read before touching translations/revisions, the reader, the book view or printed editions, notes, TSK, LXX, grammar search, grammar forms, vocab roots, personal AI keys, object storage, or when you need the editing model and priorities.
- [docs/claude/architecture.md](docs/claude/architecture.md): read before touching code of a per-roadmap feature (which folders, tables, migrations, endpoints, frontend files), scripture references, SeedDb or seed setup.
- [docs/claude/commands.md](docs/claude/commands.md): read for the full command list, running frontend checks in Docker, old frontends, EF migrations of BibleTagger, Bruno.
- [docs/seed-manifest.md](docs/seed-manifest.md): read before editing `assets/seed/manifest.json`, after a merge touching `assets/`, or to check/recompute the seed hashes (`python3 -I docs/seed-manifest-check.py [--fix]`).
- [docs/deployment.md](docs/deployment.md): read for deployment, Garage setup/backup and personal AI key configuration.
