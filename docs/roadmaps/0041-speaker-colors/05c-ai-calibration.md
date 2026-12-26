# 0041 · AI run: calibration, estimate, cost

Belongs to [05a](05a-ai-run.md); built in 0041.8b.

## Measured counts

2026-12-26, throwaway database with migration 0084 and the steps `elb1871-text`, `step-text`, `speakers`, `speaker-source`; no own tags.

| Selection | Words | Verses | Passages | OT / NT passages |
|---|---|---|---|---|
| `gaps` | 8,644 | 768 | 522 | 398 / 124 |
| `uncertain` | 16,383 | 1,180 | 292 | 269 / 23 |
| `gaps` in Matthew | — | 20 | 17 | — / 17 |

- The 8,644 open words are 7,108 (OT) and 1,536 (NT), as in [02a](02a-measurements.md#after-the-repair-00413b-2026-12-26). The plan of 0041.8 with 270 verses dates from before the repair.
- `uncertain` grew from 15,161 words (0041.3) to 16,383: the repair adds joint speakers as alternatives.
- A gap passage has at most 11 verses and 183 words, the median is 11 words.

## Calibration

Selection `calibration`: the ordinary mode with withheld speakers, on 100 verses. It stores results, never items or tags.

**Which verses** (`SpeakerCalibrationSet`, pure, version `speaker-calibration-1`):

- Certain: every quoted word of the verse has `Origin` `span`, a speaker and no alternative; no word shares a position. That excludes what 0041.3b opened, what Glyssen filled and joint speeches.
- No verse with a confirmed tag, and none of the prompt examples (`PromptVerses`) or of the three examples of [05a](05a-ai-run.md#package).
- **Dialogue** verses have two or more speakers. There are only 172 certain ones (124 OT, 48 NT): 40 and 30 are taken. **Turns** have one speaker, at least three quoted words, and another speaker in the verse before or after in the chapter (1,487 and 844): 15 and 15.
- Order: `md5("speaker-calibration-1:" + HebRefId)`, ascending; at most two verses per chapter over all groups, taken in the order OT dialogue, NT dialogue, OT turns, NT turns. The same data gives the same verses; a new version number gives others.

Today this gives 100 verses with 1,268 quoted words and 173 speeches in 25 books. Dialogues are 70 % although they are rare, because the gaps are dialogues.

**Withholding.** One verse is one passage, with the usual context.

- The quoted words of the verse are asked and show `[?]`.
- A speech that runs over the border of the verse is withheld in the context too: neighbouring words with the same speaker, without another speaker or the narrator between, show `[open]` (25 of 100 verses). Otherwise the context would give the answer away.
- `named` are the speakers of the verse; if it is only one, also the nearest other speaker of the chapter. So there are always at least two, as in a real dialogue gap. The order is `ColorRank` and says nothing.

**What is compared.** A speech is an unbroken run of asked words with one source speaker.

| Value | Meaning |
|---|---|
| `matching` | same speaker as the source |
| `border` | up to three deviating words at an end of a speech of which at least half matches, and narrator words added to a speech |
| `unknown` | answered `unknown`, or no valid answer after the retry |
| `wrong` | every other word, also `narrator` for a quoted word that is no border |
| `speechesRight` | speeches with at least half of their words matching |
| `agreement` | `matching / (words − unknown)`; narrator words added at a border do not count in either number |
| `passed` | `agreement` ≥ 95 % and `unknown` ≤ 20 % |

`agreement` leaves out `unknown`, because the prompt asks for `unknown` instead of a guess and must not be punished for it. The second condition catches a model that avoids the question.

**Stored** in `SpeakerRunPassages."Result"`: the counts, and per deviation `kind`, `from`, `to`, the words, expected and answered speaker, confidence and reason. The report sums them up. It appears in the run report on the tab "KI-Vorschläge" and as one line in the start dialog.

**A calibration counts** for the same model and prompt version, if the run is `completed`; the newest one is taken.

Built in 0041.8b: the examples of the plan excluded are John 8:41, 1 Samuel 17:37 and Matthew 22:42 (`PlanVerses`). The set on imported data is 100 verses, 1,268 words, 173 speeches in 25 books, as above. The package shows `[open]` only for context words of the same speech; open words between do not end it.

## What the 95 % mean, and what not

- It is agreement with a source that itself errs, not correctness. On 72 fresh hand-checked speeches the source was wrong in none of the 37 it still decides. With so few cases, up to 8 % errors are still possible. A deviation may be an error of the source: read the list before changing the prompt.
- The certain verses are the **easier** ones: they are certain because the text names the speaker clearly. The gaps are what the same rules could not decide. Expect a lower rate there; the calibration is an upper limit.
- 173 speeches give about ±3 percentage points at 95 %. 94 % and 96 % are the same result.
- The right speaker is always in the list here, in a real gap not always.
- Well-known verses may be in the training data of the model. That helps in the gaps too, but it does not show understanding.
- The hand-checked file `dialogue-speeches.csv` has judgements for speeches the source leaves open. Comparing the proposals of the real run with them (0041.10) is the better test, but these judgements are an AI's as well.

**Therefore a run is not blocked, but it needs a decision.** Without a passed calibration for the model and the prompt version, `calibrationNeeded` is true for `gaps` and `uncertain`: the dialog shows why, and the start needs the switch "Ohne bestandene Kalibrierung starten" (`withoutCalibration`). `range` (at most 300 verses) and `calibration` need none. The protection of the data is the review, not this number.

## Estimate

The estimate builds the real packages, as in the other modes, so estimate and run use the same plan. `SpeakerRunDataRepository` reads words, values, German text and speakers for 100 passages at a time (existing `GetOriginalWordsOfVersesAsync` and `GetStepValuesAsync`), not chapter by chapter.

- Tokens: ASCII characters 1, all others 2, divided by 3.5 (the rule of `AgentPackageBuilder` and `LxxAgentPackageBuilder`). The rule "four characters per token" of `form-fill` is far too low for Greek and Hebrew.
- Output per request: `20 + 15 × tasks + 70 × speeches`; expected speeches per task = the larger of asked blocks and asked words / 25, rounded up.
- Input = prompt + package per request; the prompt counts as cached from the second request on. Everything × `AgentRunBudget.RetryMargin` (1.3). Cost through `AgentProfile.Cost`.

With the prompt draft (2,188 tokens) and the prices in `src/UnshackledWord.Tooling.WebApi/appsettings.json`, profile `ollama`:

| | Requests | Input | of it cached | Output |
|---|---|---|---|---|
| `calibration` | 25 | 186,385 | 68,266 | 18,343 |
| `gaps`, whole Bible | 134 | 1,004,971 | 378,306 | 100,113 |
| `uncertain`, whole Bible | 109 | 787,693 | 307,196 | 84,513 |
| `gaps`, Matthew | 4 | 30,322 | 8,534 | 3,075 |
| `range`, John 8 | 5 | 28,374 | 11,378 | 4,505 |

| USD | gemma4:31b (default) | glm-5.3-flash | deepseek-v4.1-flash | mistral-large-4 | deepseek-v4-pro | kimi-k3.1-pro |
|---|---|---|---|---|---|---|
| `calibration` | 0.03 | 0.03 | 0.06 | 0.13 | 0.23 | 0.43 |
| `gaps` | 0.15 | 0.16 | 0.31 | 0.68 | 1.24 | 2.33 |
| `uncertain` | 0.12 | 0.12 | 0.25 | 0.54 | 0.98 | 1.87 |
| `gaps`, Matthew | 0.01 | 0.01 | 0.01 | 0.02 | 0.04 | 0.08 |

These are computed by a prototype of the package, not by a provider. Tokens for thinking are not included, and whether the provider bills cached input as such is only seen in a run. Without caching the default model needs about 0.18 USD for `gaps`.

**Caps**: `IAgentRunCaps` and `EffectiveMaxCost` as in `form-fill`. The profile allows 1,500,000 tokens and 2.00 USD per run. `gaps` (1.11 million tokens) and `uncertain` stay below, only `kimi-k3.1-pro` passes the cost cap with `gaps`: then raise the cap or run book by book.

**To repeat the counts**: `POST runs/estimate` with `selection` and without a book gives passages, verses, words and requests. Sonnet compares them with the tables above; a difference of more than 5 % means that package or selection deviate from this plan.

## The real run (0041.10)

Started by the maintainer, on "Sprecher prüfen", tab "KI-Vorschläge", with an own key. Costs: the tables above, default model `gemma4:31b`.

1. Read the prompt `assets/agent-prompts/speaker-tag-v1.md`. A changed text needs a new version (`-v2`), and that a new calibration.
2. "Kalibrierung (100 Verse)", about 0.03 USD. Passed from 95 % agreement and at most 20 % unclear. Read the deviations: some are errors of the source. If it fails, change the model or the prompt.
3. "Ohne Sprecher" for Matthew first (about 0.01 USD), review it, then for the whole Bible: about 0.15 USD, 0.18 without caching. The cost shown before the start counts; a run that reaches a cap can be resumed.
4. Review the answers. Compare them with `dialogue-speeches.csv`. What stays under "Offen" is left open on purpose.
5. "Wartung", export of the speaker tags; run `python3 -I docs/seed-manifest-check.py`; commit `assets/seed`.
6. Note in the index: model, cost, agreement of the calibration, share of accepted, changed, rejected and unclear answers, and whether `uncertain` (about 0.12 USD) is worth a run.

## Tests (0041.8b)

- **Set**: same input gives the same 100 verses; quotas, chapter limit and exclusions; with fewer certain verses the set is smaller and the report says how many.
- **No leak**: for every verse of a set, no mark in the package names the speaker of an asked word or of the same speech in the context; `named` has at least two entries.
- **Score**: matching, one word short, `narrator` in the middle, swapped speakers, `unknown`, an added narrator word, no valid answer.
- After a calibration `SpeakerWordTags` and `SpeakerRunItems` are unchanged.
- **Estimate**: a small selection with prices of a test profile; the warning above a cap; `calibrationNeeded` for another model or prompt version.
