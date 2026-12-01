# Agent example export from a confirmed verse (design)

Status: design only. Build number change 0.18.9 -> 0.18.10 (`Directory.Build.props` `<Version>`, `src/UnshackledWord.Web/package.json` `version`).

Goal: the maintainer confirms a verse's mapping in the reader, then opens Wartung -> tab "KI-Beispiele", enters the verse, prompt version and mode, and gets the exact `Package:` / `Answer:` JSON and a Markdown block to paste into `assets/agent-prompts/<version>.md`.

## Decisions

### D1 Answer source: the verse's live mapping, through the exporter's existing answer logic

- The answer is the **current live mapping rows** of the verse (`AgentRangeData.Mappings`, the same rows the package builder reads), not a proposal. The rows are converted 1:1 into `VerseMappingLink` (same fields: `ElbWordId`, `StepWordId`, `IsAddedWord`, `ParentElbWordId`, `PartOrder`, `GermanWordPart`, `Role`, `StrongsNumber`, `PartLemma`).
- `AgentExampleExporter.BuildAnswer` already turns a `VerseMappingLink` list into the answer of one verse against an `AgentVerseMap`, covering the v1 and v2 shapes: the shape comes from `map.Roles`, so `[g,s]` in v1 and `[g,s,role,morpheme?]` in v2, parts with a part lemma in v2, `added`, `unmapped` with a TODO reason, and the "silence keeps a hint" rule. **Extract it** unchanged into `AgentExampleAnswer.Build(...)`, which both exports call. The proposal path deserialises its JSON and calls the same method. Reason: one implementation of the answer format, and the existing tests keep guarding it.
- Mode (`redo` / `fill-open`) only changes the package (existing links as hints or as fixed). The answer logic is the same: words whose status is `fixed` are skipped, words whose live links equal their hints stay silent, all others list their full links, and a word with no live link gets `unmapped [g, "TODO: reason"]` and a warning.
- Lemmas in v1: the package shows the current lemmas (a human-edited lemma appears as `fixed-lemma`), so `answer.lemmas` is `[]`. A warning names every word with a human-edited lemma, because those lemma corrections are not in the example. Follow-up F1 lists the lemma corrections.
- `note` is never written; the maintainer writes "What to notice" by hand.

### D2 Package faithfulness: recompute it as if nobody had confirmed the verse

Problem: after confirmation, redo turns the confirmed links into hints, and the "silence keeps a hint" rule then leaves the answer empty.

Decision: the package is built in a dry run with a new flag `AgentBuildRequest.IgnoreConfirmedLinks`. Nothing is stored. It is feasible without storing anything because:
- `AgentDeterministicPass.Run` is pure: it takes the mapping rows as a parameter. The builder passes it `data.Mappings.Where(m => !m.IsConfirmed)` (`IsConfirmed` = human author, not AI). A verse saved in the editor holds only human rows (`VerseMappingRepository` writes `CreatedByUserId` = the saving user), so there are usually no stored hints left. Any AI or seed rows of the verse stay in as hints or fixed links, as the agent would have seen them.
- The statistics rule would leak the answer: `GetConfirmedPairsAsync` counts this verse's own confirmed pairs. The builder subtracts them in memory: (lower(German `Row.Lemma`), source `Row.Strongs`) of each confirmed non-added row. These are the same keys as the SQL: `m."Lemma"` and `DisambiguatedStrongs` / `RootDisambiguatedStrongsInstance`, the columns `GetRangeAsync` already reads as `Strongs`. The proper-name rule reads the same stats and is cleaned the same way.
- `AgentLemmaPass.WithRoles` (v2 roles) gets the same filtered rows.

So the package shows what the agent would get for this verse if nobody had confirmed it: AI or seed links still stored, plus the algorithm's guesses (names, statistics without this verse, articles). The answer is the confirmed result. The page says this in plain words above the result, with the i18n key `maintainer.examples.packageNote`.

**No toggle.** The other variant (live links as hints) always produces an empty answer. It would only reproduce the "every hint right, silence keeps them" lesson, and an empty answer can be written by hand. If that variant is wanted later, it is one boolean on the request (follow-up F4).

Edge cases, which become warnings rather than errors:
- A word is `fixed` in the package (name rule, or fill-open with AI/seed rows) but its live links differ: "g5 is fixed in the package, its confirmed links differ; fill-open cannot express this, use redo".
- Some words still have only unconfirmed (AI/seed) rows: "N words have unconfirmed links; the answer is silent about them".

### D3 Scope of version 1

- In scope: mapping prompts `greek-v1`, `greek-v2`, `hebrew-v1`, `hebrew-v2`, modes `redo` and `fill-open`.
- The prompt version picks the shape: `AgentPromptProvider.CarriesRoles(version)` sets `map.Roles` (v2 = role and morpheme). The server checks `^(greek|hebrew)-v[1-9][0-9]*$`, and the language must match the book (hebrew = book <= 39). Empty = `{language}-v2` from the book, as the proposal exporter does.
- Follow-ups, not cheap enough for v1:
  - **F1** lemma corrections in the answer: restore the pre-edit lemma, STTS and POS from the earliest `Elb1871MorphologyEdits.BeforeValues` of each word. Subtract this verse's words from the trusted form counts of `GetFormLemmasAsync`, then list the current values in `answer.lemmas`.
  - **F2** `lemma-greek-v1` / `lemma-hebrew-v1`: these need F1. Their answers are also role and morpheme decisions against stored links, and the pre-confirmation roles would have to come from `LinkRoleChangeSets`.
  - **F3** `lxx-tag-v1/v2`: a different builder (`LxxAgentPackageBuilder`, which marks confirmed words) and a different answer (`LxxAgentAnswer`); the before-state could come from `LxxTagAudit`. It needs its own answer builder.
  - **F4** optional "live links as hints" variant (see D2).

### D4 API

`GET api/maintainer/agent/example/verse`. FastEndpoints, `[RequiresLogin]`, `Roles(Admin, Maintainer)`, `Cache-Control: no-store`, dry run, nothing stored. It sits next to `GetExample`, in the folder `Endpoints/Maintainer/AgentMapping/GetVerseExample/`.

Request, in `Domain.WebApi/Maintainer/AgentContracts.cs`:

```csharp
public sealed class GetAgentVerseExampleRequest
{
    public string Ref { get; set; } = string.Empty;   // "Mk 1:6", "1Mo 1,1": exactly one verse
    public string? PromptVersion { get; set; }        // greek-v1|greek-v2|hebrew-v1|hebrew-v2; default {language}-v2
    public string? Mode { get; set; }                 // redo (default) | fill-open
    public bool Confirmed { get; set; }               // heading without [UNCONFIRMED]
    public int? Number { get; set; }                  // 1..99: "## Example N:" and packageId "p_exampleN"
}
```

Response: reuse `AgentExampleResponse`. Make `ProposalId` `long?` and `ProposalStatus` `string?` (null for verse examples; nulls are omitted; the proposal endpoint still sets both). Add `Mode` (string). Add `int? Number` to `GetAgentExampleRequest` too, so both exports share the Markdown builder.

Validation (FluentValidation `Validator`): `Ref` not empty, at most 50 characters; `PromptVersion` at most 50 characters and must match the regex; `Mode` must be `redo` or `fill-open` (lemma and lxx-tag give "not supported yet"); `Number` between 1 and 99.

Reference parsing: `BibleReferenceParser.Parse(ref)` (Domain, `PassageRange`, Elberfelder ref ids, English error texts). Require `StartRefId == EndRefId` and a verse, not a whole chapter; otherwise 400 "Enter exactly one verse, e.g. 'Mk 1:6'".

Errors: `AgentExampleOutcome` (existing) maps to these status codes:

| Case | Status |
|---|---|
| Unparseable ref, range or chapter, bad version or mode, language does not match the book | 400 |
| Verse has no German words (`BuildAsync` returns null; also a verse number past the end, since the Legacy parser does not check verse tables) | 404 "No Elberfelder text for {ref}" |
| Verse has no human-confirmed row (`!Mappings.Any(m => m.IsConfirmed)`) | 409 "{ref} has no confirmed mapping yet; confirm it in the reader first" |
| Dry run built no package (every word fixed) | 409 (existing text) |

Service skeleton:

```csharp
// IAgentExampleExporter gets a second method; AgentExampleExporter also takes IAgentDataRepository.
Task<AgentExampleResult> ExportVerseAsync(GetAgentVerseExampleRequest request, int userId, CancellationToken token = default);

// AgentBuildRequest
/// <summary>Example export: human mapping rows of the range are left out and their lemma/Strongs pairs subtracted from the
/// statistics, so the package shows what the agent would see had nobody confirmed the verse. Only with DryRun.</summary>
public bool IgnoreConfirmedLinks { get; init; }

// ConfirmedStats
public static ConfirmedStats Without(IEnumerable<AgentConfirmedPairRow> rows, IEnumerable<(string Lemma, string Strongs)> own);

// new: Application/Features/AgentMapping/AgentExampleAnswer.cs (extracted from the exporter, unchanged logic)
public static class AgentExampleAnswer
{
    public static Dictionary<string, object?> Build(AgentVerseMap verse, bool roles, IReadOnlyList<VerseMappingLink> links,
        IReadOnlyList<AgentLemmaChange> lemmas, string? note, List<string> warnings);
    public static VerseMappingLink ToLink(AgentMappingRow row);
    public static string Markdown(int? number, string reference, bool confirmed, string packageJson, string answerJson);
    public static string PackageId(int? number); // "p_example" + number
}
```

`ExportVerseAsync` flow:
1. Validate mode and version, and parse the ref into an `AgentRange` of one verse.
2. Call `_data.GetRangeAsync` for the verse. No German words: 404. No confirmed row: 409.
3. Call `_builder.BuildAsync` with `DryRun = true`, `IgnoreConfirmedLinks = true`, `PromptVersion`, `Maps`. If no package was built: 409.
4. Run `AgentExampleAnswer.Build` with the rows from step 2 converted by `ToLink`, `lemmas: []`, `note: null`, and add the D1/D2 warnings.
5. Serialise with the existing `Compact` options, set the packageId on the package and the answer, and build the Markdown.

The builder throws `InvalidOperationException` when `IgnoreConfirmedLinks` is set without `DryRun`.

### D5 Frontend

- `MaintainerPage.tsx`: add `"examples"` to `MAINTAINER_TABS` after `"ai"`. `visibleTabs` needs no change, because reviewers still only get `revision`. Add `content.examples = <AgentExampleSection />`.
- `pages/agent/AgentExampleSection.tsx` (new section, like `AgentRunsSection`):
  - Heading, intro, and a form (`<form onSubmit>`): `TextField` reference (required, placeholder "Mk 1:6"); `Select` prompt version (`""` = automatic, then greek-v2, greek-v1, hebrew-v2, hebrew-v1); `Select` mode (redo, fill-open); `TextField` example number (optional, `inputMode="numeric"`); `Switch` "Bestätigt (ohne [UNCONFIRMED])"; `Button` primary "Erzeugen" with `type="submit"`.
  - The form state stays in the section. Submit copies it into `submitted`. `useAgentVerseExample(submitted)` (useQuery, key `agentKeys.verseExample(req)`, `enabled: !!submitted`, `retry: false`, `gcTime: 0`), so typing re-renders only the form.
  - States: before the first submit, an `EmptyState` with a short hint. While loading, the button shows "Wird erzeugt …" and is disabled. Errors use `FormError` with `describeApiError` (the server text for 400/404/409).
  - Result (`ExampleResult`, a `memo` in the same file, which gets only `response`): first `maintainer.examples.packageNote` as a muted paragraph, then the warnings as a `<ul>` with a `StatusBadge tone="warning"` count, then three `CopyBlock`s: Paket, Antwort, Markdown.
- **New shared component, to be approved by the maintainer first:** `components/CopyBlock.tsx`, `memo`. Props `label`, `text`, `copyLabel`, `copiedLabel`, `failedLabel`. It renders a heading, a scrollable `<pre>` (font-mono, token colours, `overflow-x-auto`, `whitespace-pre`, no wrap so the JSON stays exact) and a `Button variant="secondary"` that calls `navigator.clipboard.writeText`. The "Kopiert" state lives inside the block and resets after 2 s; failure shows `FormError`. Reason: three identical blocks, and the same pattern already exists twice (`ApiTokensSection`, `InviteCodeManager`). If it is not approved, the fallback is the same thing as a page-local component in the section file, registered in `Components.md` under its path.
- `lib/agent/types.ts`: `AgentExampleResponse` and `AgentVerseExampleRequest`. `lib/agent/api.ts`: `verseExample(req, signal)` -> `api.get` on `/maintainer/agent/example/verse?` with `URLSearchParams`. `lib/agent/queries.ts`: key and hook.
- i18n (`de.ts` / `en.ts`):
  - `maintainer.tabs.examples`: "KI-Beispiele" / "AI examples"
  - `maintainer.examples.title`: "Beispiele für die KI-Prompts" / "Examples for the AI prompts"
  - `.intro`: "Bestätige zuerst die Zuordnung des Verses im Leser. Hier entstehen dann Paket, Antwort und Markdown für assets/agent-prompts." / "Confirm the verse's mapping in the reader first. This produces the package, answer and Markdown for assets/agent-prompts."
  - `.reference`: "Vers" / "Verse"; `.referencePlaceholder`: "Mk 1:6"
  - `.promptVersion`: "Prompt-Version" / "Prompt version"; `.promptAuto`: "Automatisch (v2 der Sprache)" / "Automatic (v2 of the language)"
  - `.mode`: "Modus" / "Mode"; `.modes.redo`: "Neu zuordnen (redo)" / "Redo"; `.modes.fill-open`: "Nur offene Wörter (fill-open)" / "Fill open words"
  - `.number`: "Beispielnummer" / "Example number"
  - `.confirmed`: "Bestätigt (Überschrift ohne [UNCONFIRMED])" / "Confirmed (heading without [UNCONFIRMED])"
  - `.generate` / `.generating`: "Erzeugen" / "Wird erzeugt …" and "Generate" / "Generating …"
  - `.empty`: "Vers eingeben und Erzeugen drücken." / "Enter a verse and press Generate."
  - `.failed`: "Beispiel konnte nicht erzeugt werden." / "Could not build the example."
  - `.packageNote`: "Das Paket zeigt den Vers so, wie die KI ihn sähe, wenn noch niemand ihn bestätigt hätte: gespeicherte KI- und Seed-Verknüpfungen und die Vorschläge des Algorithmus (Namen, Statistik ohne diesen Vers, Artikel). Die Antwort ist die jetzt bestätigte Zuordnung. Lemmata stehen im Paket im aktuellen Stand; Lemma-Korrekturen fehlen in der Antwort." / "The package shows the verse as the AI would see it if nobody had confirmed it yet: stored AI and seed links plus the algorithm's guesses (names, statistics without this verse, articles). The answer is the mapping as confirmed now. Lemmas appear in their current state; lemma corrections are not in the answer."
  - `.warnings`: "Hinweise" / "Notes"; `.package` / `.answer` / `.markdown`: "Paket" / "Antwort" / "Markdown" and "Package" / "Answer" / "Markdown"
  - `.copy` / `.copied` / `.copyFailed`: "Kopieren" / "Kopiert" / "Kopieren fehlgeschlagen" and "Copy" / "Copied" / "Copy failed"
  - The server warnings stay English, like the other maintainer diagnostics. This is a known limitation, noted in the section.

## File list

Backend:
- `src/UnshackledWord.Application/Features/AgentMapping/AgentExampleAnswer.cs` (new; logic extracted from the exporter)
- `src/UnshackledWord.Application/Features/AgentMapping/AgentExampleExporter.cs` (calls the extracted logic; adds `ExportVerseAsync`; constructor also takes `IAgentDataRepository`)
- `src/UnshackledWord.Application/Features/AgentMapping/AgentPackageBuilder.cs` (`IgnoreConfirmedLinks`)
- `src/UnshackledWord.Application/Features/AgentMapping/AgentDeterministicPass.cs` (`ConfirmedStats.Without`)
- `src/UnshackledWord.Domain.WebApi/Maintainer/AgentContracts.cs` (new request; `Number`; response fields made nullable, plus `Mode`)
- `src/UnshackledWord.Tooling.WebApi/Endpoints/Maintainer/AgentMapping/GetVerseExample/Endpoint.cs` (new, with its Validator)
- `api/unshackled-word/Maintainer/GetAgentVerseExample.bru` (new)

Frontend (`src/UnshackledWord.Web/src/`):
- `pages/MaintainerPage.tsx`, `pages/MaintainerPage.test.tsx`
- `pages/agent/AgentExampleSection.tsx` and `.test.tsx` (new)
- `components/CopyBlock.tsx` and `.test.tsx` (new, after approval)
- `lib/agent/api.ts`, `lib/agent/types.ts`, `lib/agent/queries.ts`
- `i18n/de.ts`, `i18n/en.ts`

Docs and version:
- `Components.md` (`CopyBlock`)
- `docs/claude/architecture.md` (agent mapping line: example export, `api/maintainer/agent/example[/verse]`, tab "KI-Beispiele")
- `Directory.Build.props` and `src/UnshackledWord.Web/package.json` -> 0.18.10
- CLAUDE.md: no change (it only links to architecture.md).

## Test plan

Backend (`tests/UnshackledWord.Application.Tests/Features/AgentMapping/`):
- `AgentExampleExporterTests`: the two existing tests stay green after the extraction. Add:
  - Verse export with fakes (data repo and builder): confirmed rows that differ from the algorithm's hints are written out; a matching hint stays silent; a word without a link gives `unmapped` TODO plus a warning; the v1 shape `[g,s]` against v2 `[g,s,role,morpheme]` with the same rows; `Number = 3` gives `p_example3` and `## Example 3: ...`; `Confirmed` drops `[UNCONFIRMED]`.
  - Errors: range ref -> BadRequest; greek version with an OT book -> BadRequest; no German words -> NotFound; no confirmed row -> Conflict; lemma and lxx-tag modes -> BadRequest.
- `AgentPackageBuilderTests`: with `IgnoreConfirmedLinks`, human rows do not appear as hints (redo) or fixed links (fill-open), AI rows still do; a statistics hint that relied only on this verse's own confirmation disappears, while one with enough confirmations elsewhere stays; the flag without `DryRun` throws.
- `ConfirmedStats.Without`: unit test of the subtraction, which never goes below 0.
- Endpoint test, if the project has endpoint tests for Maintainer (check `tests/` for `GetExample`): a reviewer gets 403 and the response carries `no-store`.

Frontend (Vitest, run in Docker: `docker compose run --rm --no-deps unshackledword.web bun run check` and the tests):
- `MaintainerPage.test.tsx`: maintainers see the tab "AI examples" last, reviewers do not (still `["Revision"]`), and `?tab=examples` opens it.
- `AgentExampleSection.test.tsx`: the empty state before submit; submit calls the API with the right query (ref, promptVersion, mode, confirmed, number); the loading state; a 409 shows the server text; success shows the package note, the warnings and three blocks with the exact strings; copy writes the block's text (mock `navigator.clipboard`).
- Render count (CLAUDE.md): typing in the reference field does not re-render `ExampleResult` or any `CopyBlock`; clicking "Copy" on one block re-renders only that block (spy counters on the memo components).
- `CopyBlock.test.tsx`: copied state, reset after 2 s (fake timers), failure message.
- `VersionSyncTests` passes after the bump.

## Task list (Sonnet implementer)

Backend first, one commit:
1. Extract `BuildAnswer` and the Markdown/packageId building into `AgentExampleAnswer` (`Number` support, `ToLink`); point the proposal export at it; existing tests stay green.
2. Add `ConfirmedStats.Without` and `AgentBuildRequest.IgnoreConfirmedLinks` in the builder (filter the rows for the pass and `WithRoles`, subtract the verse's own pairs, guard on `DryRun`); add the builder tests.
3. Contracts: `GetAgentVerseExampleRequest`, `Number` on the proposal request, nullable proposal fields plus `Mode` on the response.
4. `ExportVerseAsync` (ref parsing via `BibleReferenceParser`, version and mode checks, errors, warnings); constructor plus DI (`ServiceCollectionExtensions` already registers the exporter; `IAgentDataRepository` must be resolvable); add the exporter tests.
5. The `GetVerseExample` endpoint and validator, plus the Bruno file; `dotnet build` and `dotnet test`.

Frontend second, one commit (only after the maintainer has approved `CopyBlock`):
6. Types, api, query hook.
7. `CopyBlock` plus its test and `Components.md`.
8. `AgentExampleSection` plus its tests; the tab in `MaintainerPage` plus test updates; i18n de and en.
9. Docs (`architecture.md`), version 0.18.10 in both files, Docker check (type check, Biome, tests).
