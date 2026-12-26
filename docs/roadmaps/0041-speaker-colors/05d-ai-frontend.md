# 0041 · AI run: frontend

Tab "KI-Vorschläge" on `/edit/speakers`, first of the three (Admin/Maintainer). Endpoints: [05b](05b-ai-review.md#endpoints). Built in two sittings: 0041.8f run, 0041.8g review.

**No new shared component is needed.** Reused: `Dialog`, `Select`, `Switch`, `TextField`, `Button`, `StatTile`, `StatusBadge`, `ProgressBar`, `FormError`, `EmptyState`, `Pagination`, `StrongsGermanAgentFields` (prop `store`), `SpeakerName`, `SpeakerPicker`. Everything below is a page part in `pages/speakerReview/`, not for `components/`. Register them in `Components.md`. Nothing here needs approval.

## Parts

| Part | Task and own state |
|---|---|
| `SpeakerAiTab` | Order: `SpeakerRunCard`, filters, list. Only the filters are state, and they are in the URL (`book`, `run`, `confidence`, `state`, `page`) |
| `SpeakerRunCard` | Newest `speaker-tag` run (from `useAgentRuns` by mode, then `useAgentRun`), progress, cancel, resume, report; button "KI-Lauf starten …". It polls, so it is a sibling of the list and never its parent |
| `SpeakerRunDialog` | Draft of the start, estimate, start. Mounted only while open |
| `SpeakerRunReport` | `<details>` with the counts, unknown and refused passages, calibration result |
| `SpeakerAiList` | Query of the page, selection, action bar |
| `SpeakerAiRow` (`memo`) | One item; own state for comparison, change, requests |

`TABS` becomes `["ai", "proposals", "open"]`, default `ai`. Existing links with `?tab=` stay valid; links without it that mean suggestions get `?tab=proposals`.

API functions go to `lib/speakerAi/api.ts` with a remembered profile choice (`createAgentChoiceStore("uw.speakerAi.agent")`). Query keys start with `["speakers", "ai"]`, so the existing invalidation of `["speakers"]` covers them. `formatRunScope` in `lib/agent/format.ts` and `agent.modes` need the new mode, because the runs list under "Wartung" shows it too.

## Start dialog

Fields from top to bottom:

1. **Auswahl** (`Select`): "Kalibrierung (100 Verse)", "Ohne Sprecher", "Unsichere Zuordnungen", "Bestimmte Stelle". Preselected: calibration if none has passed for the chosen model, otherwise "Ohne Sprecher".
2. **Buch** (`Select`, "Alle Bücher"), for a passage without "all" and with chapter and verse from/to. Hidden for the calibration.
3. **Höchstens … Stellen** (`TextField`, empty = all) and the `Switch` "Auch abgelehnte, offene und unklare Stellen erneut fragen". Hidden for the calibration.
4. Profile and model (`StrongsGermanAgentFields`), which shows the key hint.
5. **Estimate**: `useQuery` on the request as in `FormFillRunCard`, with typed fields debounced by 400 ms. `StatTile`s: passages, words, requests, tokens, cost. Without a price "Preis unbekannt", never 0. Warnings as text.
6. **Calibration line**: "Kalibriert am {{date}}: {{percent}} % Übereinstimmung" with a badge, or "Dieses Modell ist noch nicht kalibriert." If `calibrationNeeded`: the `Switch` "Ohne bestandene Kalibrierung starten" and the button "Zuerst kalibrieren", which only changes the selection.
7. "Lauf starten" and "Abbrechen".

"Lauf starten" is disabled without a current estimate, while the estimate loads, with an unusable profile, and while the calibration switch is needed and off. The switch goes back to off when model, profile or selection change. After the start the dialog closes and focus returns to the button. A 409 is shown in the dialog as "Es läuft bereits ein Sprecher-Lauf."

## Progress and report

- While a run is active: `ProgressBar` with answered of all passages, tokens and cost so far, "Abbrechen". The generic `AgentRunDto` has no passage counts, so the card polls the report beside the run with the interval of `useAgentRun`.
- Finished, cancelled, failed or stopped at the cap: status badge, the status note as text, "Fortsetzen" if `canResumeRun`.
- When the run ends, `["speakers", "ai"]` is invalidated once. During the run a line "Neue Vorschläge laden" appears above the list instead of rows moving under the pointer.
- Report: `StatTile`s for proposed, unknown, refused, unchanged; the review state; a list of unknown and refused passages with reason and a link to the editor.
- Calibration report: agreement in percent with the threshold, matching, wrong, border, unknown, right speeches of all, and the deviations (reference, words, "Quelle: …", "KI: …", reason). Below it always: "Gemessen wird die Übereinstimmung mit der Quelle, die selbst Fehler enthält. Die geprüften Stellen sind leichter als die offenen."

## List and row

Filters: book, run, confidence (all, high, low), state ("Offen", "Entschieden", "Ohne Antwort"). 20 rows per page.

A row shows: reference (link to the reader), confidence badge, the words in the original (`dir="auto"`), "Vorher: … → Nachher: …" with `SpeakerName`, "Begründung der KI: …", and for stale items the text of `speakerReview.staleText`. Actions:

- **Vergleich zeigen**: the comparison of `SpeakerProposalPreview`, loaded only when opened. That component today takes a `SpeakerProposalReviewItem`; give it `words` and a `load` function instead, so both tabs use it.
- **Annehmen**, **Ablehnen** (at once, no reason).
- **Ändern**: opens `SpeakerPicker` in the row, with the speakers of the answer and `canCreate`; "Übernehmen" saves this speaker. "Bereich im Reader ändern" links to the editor (`passageHref` with edit).
- "Ohne Antwort" rows have no accept: reason, "Vermutet: {{name}}", and the link to the editor. If `suggestedSpeakerId` exists, the name is a `SpeakerName`.

**Several at once.** Each pending row that is not stale has a native checkbox, as in `BulkReplacePage` (there is no shared one). The bar above the list: "Alle auf dieser Seite", "{{count}} ausgewählt", "Auswahl annehmen", "Auswahl ablehnen". One request with the ids; rejecting several asks once in a `Dialog`. The selection is per page and is cleared by filter and page changes. After the answer: "{{ok}} angenommen, {{failed}} nicht möglich", and refused rows stay with their reason.

**Render rule.** `SpeakerAiRow` gets `item`, `speakers`, `books`, `level`, `selected` (boolean) and stable callbacks, never the set of selected ids. Checking one row renders that row and the bar only. Comparison, picker and requests are state of the row. A render-count test covers: check one row, open one comparison, one poll of the run (0 rows render).

## States

| State | Display |
|---|---|
| never a run | `EmptyState`: "Noch kein KI-Lauf." with the start button |
| run without open proposals | "Kein Vorschlag wartet auf Prüfung." |
| loading, load error | as on the other tabs |
| estimate 404 | "In dieser Auswahl ist nichts mehr offen." Start disabled |
| no usable profile | text of the existing agent fields |
| cap reached | "Kostengrenze erreicht" with "Fortsetzen" |
| decided by someone else | the row shows "Bereits entschieden.", the list reloads |
| stale | badge "Veraltet", only "Ablehnen" and the link |

## Narrow screens and access

- Below `sm` the dialog fields stand under each other, the `StatTile`s in two columns, the row actions wrap. The action bar stays in the flow (not sticky). No horizontal scrolling at 320 px; report lists are lists, not tables.
- Colour is never the only sign: speakers are named, confidence is a word. Each checkbox and button has the reference in its `aria-label`. Results are announced with `role="status"` as on the other tabs.
- After a decision focus moves to the next row, otherwise to the list heading.
- Names and reasons are rendered as text; no Markdown, no `dangerouslySetInnerHTML`.

## Texts (`speakerReview.ai.*`)

| Key | de | en |
|---|---|---|
| `tabs.ai` (in `speakerReview`) | KI-Vorschläge | AI proposals |
| `start` / `dialogTitle` | KI-Lauf starten … / Sprecher bestimmen lassen | Start AI run … / Let AI determine speakers |
| `selection` | Auswahl | Selection |
| `selections.calibration` / `gaps` | Kalibrierung (100 Verse) / Ohne Sprecher | Calibration (100 verses) / Without a speaker |
| `selections.uncertain` / `range` | Unsichere Zuordnungen / Bestimmte Stelle | Uncertain assignments / Specific passage |
| `limit` | Höchstens so viele Stellen (leer = alle) | At most this many passages (empty = all) |
| `askAgain` | Auch abgelehnte, offene und unklare Stellen erneut fragen | Also ask again about rejected, pending and unclear passages |
| `estimate.passages` / `words` / `requests` | Stellen / Wörter / Anfragen | Passages / Words / Requests |
| `estimate.tokens` / `cost` / `noPrice` | Tokens (geschätzt) / Kosten (geschätzt) / Preis unbekannt | Tokens (estimated) / Cost (estimated) / Price unknown |
| `estimate.nothing` | In dieser Auswahl ist nichts mehr offen. | Nothing is left open in this selection. |
| `calibration.passed` / `failed` | Kalibriert am {{date}}: {{percent}} % Übereinstimmung / Nicht bestanden am {{date}}: {{percent}} % Übereinstimmung | Calibrated on {{date}}: {{percent}} % agreement / Not passed on {{date}}: {{percent}} % agreement |
| `calibration.none` / `first` | Dieses Modell ist noch nicht kalibriert. / Zuerst kalibrieren | This model has not been calibrated yet. / Calibrate first |
| `calibration.ignore` | Ohne bestandene Kalibrierung starten | Start without a passed calibration |
| `calibration.limits` | Gemessen wird die Übereinstimmung mit der Quelle, die selbst Fehler enthält. Die geprüften Stellen sind leichter als die offenen. | This measures agreement with the source, which has errors itself. The checked passages are easier than the open ones. |
| `calibration.border` / `wrong` / `right` | Grenze verschoben / Anderer Sprecher / Reden richtig | Border shifted / Different speaker / Speeches right |
| `calibration.source` / `answer` | Quelle: {{speaker}} / KI: {{speaker}} | Source: {{speaker}} / AI: {{speaker}} |
| `submit` / `active` | Lauf starten / Es läuft bereits ein Sprecher-Lauf. | Start run / A speaker run is already active. |
| `progress` / `loadNew` | {{done}} von {{total}} Stellen / Neue Vorschläge laden | {{done}} of {{total}} passages / Load new proposals |
| `report.title` | Vorgeschlagen: {{proposed}}, unklar: {{unknown}}, verworfen: {{invalid}} | Proposed: {{proposed}}, unclear: {{unknown}}, refused: {{invalid}} |
| `confidence.high` / `low` | Sicher / Unsicher | Confident / Unsure |
| `reason` / `suspected` | Begründung der KI: {{reason}} / Vermutet: {{name}} | Reason given by the AI: {{reason}} / Suspected: {{name}} |
| `change` / `apply` / `editRange` | Ändern / Übernehmen / Bereich im Reader ändern | Change / Apply / Change the range in the reader |
| `select` / `selectPage` / `selected` | Auswählen: {{reference}} / Alle auf dieser Seite / {{count}} ausgewählt | Select: {{reference}} / All on this page / {{count}} selected |
| `acceptSelected` / `rejectSelected` | Auswahl annehmen / Auswahl ablehnen | Accept selection / Reject selection |
| `result` | {{ok}} erledigt, {{failed}} nicht möglich | {{ok}} done, {{failed}} not possible |
| `states.pending` / `decided` / `unknown` | Offen / Entschieden / Ohne Antwort | Pending / Decided / Without an answer |
| `decidedMeanwhile` | Bereits entschieden. | Already decided. |
| `never` / `empty` | Noch kein KI-Lauf. / Kein Vorschlag wartet auf Prüfung. | No AI run yet. / No proposal is waiting for review. |

`agent.modes["speaker-tag"]`: "Sprecher bestimmen" / "Determine speakers". Accept, reject, comparison, stale and decided texts are those of `speakerReview`.

## Tests

- **0041.8f**: estimate request per selection; start disabled in the cases above; the calibration switch resets; no price shows no 0; progress, cancel and resume; report with a calibration; 409.
- **0041.8g**: accept, change to another speaker and to the narrator, reject, several with one stale; "Ohne Antwort" has no accept; render counts; a reason containing `<b>` appears as text.
- By hand with a fake provider and imported data, in light and dark, 320 px and desktop: the acceptance of [06](06-tasks.md).

## Built in 0041.8f

Where the build differs from the plan above:

- The tab holds only `SpeakerRunCard`. The line "Neue Vorschläge laden", the empty state "Kein Vorschlag wartet auf Prüfung." and the filters come with the list in 0041.8g.
- `SpeakerRunReport` is a child of the card; it shows once the run is no longer active. "unchanged" counts words, not speeches.
- The mode label is `agent.mode.speaker-tag` (not `agent.modes`), the scope labels `agent.runs.scopeSpeakers` / `scopeAllBooks`.
- The preselection asks the `gaps` estimate once; touching a field pins the selection.
- A run stopped at a cap resumes through `ResumeForm` of the runs list (exported from `AgentRunsSection`), which asks for higher caps.
- The status note, refusal and failure reasons and the key warnings are the server's texts, partly English. The dialog words the cap and price warnings itself.
- Shorter tile titles than in the plan, so nothing is cut at 390 px ("Gleich", "Verschoben"; at 320 px since 0041.11).
- No new shared component, no new dependency.

## Built in 0041.8g

Where the build differs from the plan above:

- The list is `SpeakerAiList` beside `SpeakerRunCard`; filters (`SpeakerAiFilters`), list and row are three parts. The URL keys are `state`, `book`, `run`, `confidence`, `page`.
- Outcomes of decisions, also of single rows, are announced above the list with the reference ("Matthäus 17,26: Bereits entschieden."), because a decided row has already left the pending list.
- Rows are kept by id across reloads (`shareById`): React Query compares by index, which would render every row after a removed one again.
- Several speeches of one verse share their reference, so checkbox, buttons and results name the first word too ("Johannes 8,41, ab Wort 12"; 0041.11).
- "Ändern" lists the speakers of the answer without colour dots, for the reason below (0041.11).
- A row names the speakers without colour dots: the colours depend on the whole chapter and are shown in the comparison and the reader.
- The run card shows of the server's status note only what follows the counts, once the report is there (for example a stop reason).
- New texts are under `speakerReview.ai.list.*`.
- Checked in a browser against imported data (Matthew, Luke) with a local fake provider; no real provider was called.

