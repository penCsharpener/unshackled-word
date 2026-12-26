# Commands

Referenced from CLAUDE.md; read when you need the full command list, frontend Docker commands, old frontends, EF migrations for BibleTagger or the Bruno collection.

.NET 11 solution (`UnshackledWord.slnx`); the `.ps1` scripts in the root are thin `dotnet run/watch` wrappers.

```sh
docker run --name unshackledword.database -e POSTGRES_PASSWORD=test -p 5432:5432 -d postgres:18   # or: docker compose up -d (full stack; needs .env, see README)
dotnet run --project src/UnshackledWord.Tooling.Postgres.Migration   # 1. schema (run-db-migration.ps1)
dotnet run --project src/UnshackledWord.Tooling.SeedDb               # 2. download + import data (run-db-setup.ps1); downloads cached in ./temp
dotnet watch run --project src/UnshackledWord.Tooling.WebApi         # 3. API (run-api.ps1)
dotnet watch run --project src/UnshackledWord.Tooling.BibleTagger    # Blazor tagging UI (run-web.ps1)
dotnet run --project src/UnshackledWord.Tooling.SeedDb -- speaker-check   # speaker colours of German and Septuagint words against the original words, report in temp/speakers/consistency-*.tsv (--dump: every coloured German word, --level N); needs the speaker data
dotnet build UnshackledWord.slnx
dotnet test                                                          # tests use Microsoft Testing Platform (see tests/Directory.Build.props)
dotnet test tests/UnshackledWord.Domain.Tests                        # single project (this SDK rejects `dotnet test --project`)
dotnet run --project tests/UnshackledWord.Domain.Tests -- --filter-method "*Name*"   # single test: test projects are MTP executables, filters go after `--`
```

The new frontend is `src/UnshackledWord.Web` (React/Vite/Bun/Tailwind/Biome/Vitest, not in the `.slnx`). It runs only in Docker (service `unshackledword.web`, port 5173, `node_modules` in a named volume). Run its commands inside the container, e.g. `docker compose run --rm --no-deps unshackledword.web bun run check` (typecheck + lint + `check:components` + tests); `bun run format` auto-fixes. Dev server: `docker compose up unshackledword.web`. API base URL comes from `VITE_API_URL`. Components live flat in `src/components` and must be listed in `Components.md` (repo root, mounted into the web container).

Old frontends (reference only, each independent, in `src/`): `UnshackledWord.AstroWeb` (`npm install && npm run dev`, needs `.env` with `PUBLIC_API_DOMAIN=http://localhost:5142/api`, Biome for lint), `UnshackledWord.SvelteWeb` (bun), `UnshackledWord.ElbTagger.WebApp` (Next.js). Only AstroWeb is documented in README; the other two are not in the `.slnx`.

EF migrations for BibleTagger (run in `src/UnshackledWord.Tooling.BibleTagger`): `dotnet ef migrations add <Name> --output-dir Data/Migrations`; the generated idempotent script is copied manually into `UnshackledWord.Tooling.Postgres.Migration/scripts/` (see README).

`api/unshackled-word/` is a Bruno collection for hitting the Web API.
