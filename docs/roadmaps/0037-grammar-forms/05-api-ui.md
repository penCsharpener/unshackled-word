# 0037 · API and UI

Click dummy: [click-dummy.html](click-dummy.html) (mock data for λύω and קוּם, light/dark, mobile).

## Code layout

| Where | What |
|---|---|
| `Application/Features/GrammarForms` | `ParadigmLayoutBuilder`, `FormKeyNormalizer`, `LemmaGroupKey`, gloss answer validator |
| `Infrastructure/GrammarForms` | `GrammarFormsRebuildService`, `GrammarFormsRepository`, `FormGlossRunService`/`Executor` |
| `Domain.WebApi/GrammarForms` | contracts |
| `Tooling.WebApi/Endpoints/GrammarForms` | public reads; `Endpoints/Maintainer/GrammarForms` rebuild, status, gloss runs and review |
| `Tooling.SeedDb` | verb `grammar-forms` (rebuild), step after the LXX and vocab steps in `SeedCatalog` |

## Endpoints

Public, rate-limit group `Search`, `Cache-Control: public, max-age=300`:

- `GET api/grammar/lemmas?q=&language=&take=20` → `[{ lemmaKey, lemma, transliteration, gloss, baseStrongs, variants, partOfSpeech, counts: { nt, ot, lxxConfirmed, lxxProposed } }]`. `q` is split into tokens: a token matching `^[GHgh]\d+[A-Z]?$` filters on Strong's (base or variant), every other token matches lemma without diacritics, transliteration or gloss by prefix. `λύω G3089` uses both.
- `GET api/grammar/lemmas/{lemmaKey}?corpus=&variant=` → `{ group, sections: [{ id, titleKey, titleArgs, tables: [{ id, titleKey, rowKeys, columnKeys, cells: [{ row, col, forms: [{ form, spellings, code, corpus, status, count, gloss?, glossStatus? }] }] }] }] }`. Proposed glosses only for maintainers.
- `GET api/grammar/lemmas/{lemmaKey}/rows?corpus=&variant=` → the group's `LemmaForms` rows with decoded keys (`MorphologyKey` strings) and the gloss as for the lemma read; for the "Datenzeilen" block, loaded on demand.
- `GET api/grammar/lemmas/{lemmaKey}/occurrences?code=&formKey=&corpus=&status=&page=` → verse hits (reference, Elb1871 verse text with the word marked, original form), 30 per page.

Maintainer (`Admin`/`Maintainer`):

- `POST api/maintainer/grammar-forms/rebuild` (202, background, advisory lock), `GET api/maintainer/grammar-forms/status` → last runs, row counts per corpus/status, `stale` when a source changed after the last run (max `UpdatedAt` of `LxxWordTags`, STEP import date).
- Added forms: `POST api/maintainer/grammar-forms/additions` (`lemmaKey`, `strongs`, `code`, `suffix`, `form`, `source`, `gloss?`), `PUT …/additions/{id}`, `DELETE …/additions/{id}`; 409 when the form is attested or already added, 400 when the code does not fit the lemma or the form has foreign letters. Each answers with the group's updated sections so the page re-renders without a second call.
- Gloss runs: `api/maintainer/grammar-forms/gloss-runs` (estimate, start, report) as in the other agent modes; `GET/PUT api/maintainer/grammar-forms/glosses?status=proposed` for the review list (confirm, edit, reject).
- AI-proposed added forms (0037.10–0037.11f): `GET/PUT api/maintainer/grammar-forms/additions/review` (`lemma`, `status`, `tableFilter`, `page`; actions confirm, edit, reject; 409 when a proposal has become attested); form-fill runs `api/maintainer/grammar-forms/additions/runs` (`estimate`, start, `{runId}/report`).

## Pages

- **Header:** entry "Grammatik" after "Lernen" (`nav.grammar`, `/grammar`).
- **`/grammar`** (no lemma): search field (`TextField type="search"` with suggestions), language chips (Alle · Griechisch · Hebräisch/Aramäisch), a short explanation and a few example lemmas (λύω, λόγος, ἀγαθός, קוּם, דָּבָר).
- **Width:** `/grammar` uses the whole window width, also beyond `--container-page-wide` (120rem) on 4k screens: `AppShell` gets a per-route option `width: "full"` that drops `max-w-page-wide` from the header bar, `<main>` and the footer, so menu and tables share the same left edge. The search field and the start page text keep their own max width.
- **`/grammar/:lemmaKey`**: header card (lemma, transliteration, gloss, Strong's chips, counts per corpus, link to the Strong's page), controls row (corpus, variants, view toggle), then the sections of [04-paradigms.md](04-paradigms.md) as cards with a table of contents on wide screens, and last the "Datenzeilen" block behind its switch. Each section card is collapsible; sections with no forms are absent.
- **Verse panel**: header "λύσας · V-AAP-NSM · Aorist Partizip Aktiv, Nom. Sg. m. · 2 Stellen", the gloss, then the hits; each hit links to the chapter.
- **Wartung → Import/Export Daten:** card "Grammatikformen" (last rebuild, counts, stale hint, button "Neu aufbauen").
- **Wartung → KI-Läufe:** run card mode `form-gloss`; review list "Formen-Glossen" (lemma, code, label, proposal, confirm/edit/reject).
- **Wartung → KI:** run card "Formen ergänzen (KI)" (mode `form-fill`); tab "Formen-Vorschläge" (lemma, slot label, proposed form, attested forms of the same table; confirm/edit/reject).
- **Add dialog** (maintainers): `Dialog` with form (original font, RTL for Hebrew), code (fixed when opened from a cell; otherwise dropdowns per key that build the code, the code field editable for experts, the decoded label shown live), source/note, optional German; errors inline.
- **Strong's page and word detail:** link "Alle Formen" → `/grammar/:lemmaKey`.

## Components

New (propose in chat before building): `ParadigmTable` (generic grid: caption, row/column headers, cells with `FormChip`s; sticky row headers; horizontal scroll inside its card; a `ParadigmTableGroup` wrapper per section equalizes row heights per row key for the tables on one visual line, measured with a `ResizeObserver` and re-run on wrap changes, collapse and font load) and `FormChip` (form, count, corpus/proposed marking, gloss line, `onSelect`). Reused: `TextField` (suggestions), `Tabs` or chip buttons for corpus, `Switch`, `StatusBadge`, `Pagination`, `EmptyState`, the verse side panel shell. Render-count test: selecting a cell re-renders only the old and new cell and the panel.
