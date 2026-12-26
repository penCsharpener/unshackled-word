# 0041 · AI run: selection, package, answer

Agent mode `speaker-tag` (0041.8a and 0041.8b). It copies `form-fill` (roadmap 0037.11): own service and executor in `Infrastructure`, pure code in `Application`, one `AgentRuns` row, so key, caps, cost, cancel and resume are those of every run. Storage and review: [05b](05b-ai-review.md). Calibration, estimate and cost: [05c](05c-ai-calibration.md). Frontend: [05d](05d-ai-frontend.md).

## Where the code goes

| Place | Content |
|---|---|
| `Application/Features/Speakers/AiRun` (pure) | `SpeakerRunSelections`, `SpeakerRunPassages` (grouping), `SpeakerCandidates`, `SpeakerPackage` (text, JSON, number map, batches, token estimate), `SpeakerAnswerValidator` (parse and check), `SpeakerPackageLoader` (fresh data for 100 passages at a time), `SpeakerCalibrationSet`, `SpeakerCalibrationScore`, the interfaces |
| `Infrastructure/Speakers/AiRun` | `SpeakerRunDataRepository` (reads), `SpeakerRunRepository` (writes), `SpeakerTagger` (one batch with its retry, as `FormFiller`), `SpeakerRunService` (estimate, start), `SpeakerRunExecutor` |

Built in 0041.8a: the mode name, the prompt language, the schema and the two services of the reads. Built in 0041.8b: the dispatch (`AgentRunManager`, `Tooling.AgentWorker`); `ScopeOf` answers `speakers` (whole Bible) or `speakers:<book>`. Also pure in `Application`: `SpeakerItemPlanner` (what an answer amounts to).

Registration, each beside `FormFill`: `AgentModes.SpeakerTag = "speaker-tag"`, `AgentPromptProvider.SpeakerTagLanguage = "speaker-tag"`, `AgentAnswerSchema.SpeakerTagJson` and `ForLanguage`, `AgentRunManager` (dispatch and `ScopeOf`), `Tooling.AgentWorker/Program.cs` (dispatch and the list of modes without verse counters), `ServiceCollectionExtensions` in `Infrastructure/Repositories`. Starting is only possible through the API of 05b; the CLI can resume.

| `AgentRuns` column | Meaning |
|---|---|
| `BibleBookId` | book of the selection, 0 = whole Bible |
| `FromHebRefId`, `ToHebRefId` | the range (BBCCCVVV); otherwise 1001001 and 66999999, or the ends of the book |
| `IncludeConfirmed` | "ask again" (below) |
| `EstimatedTokens` … `MaxCostUsd` | as in `form-fill` |

Selection and passages are in the new tables `SpeakerTagRuns` and `SpeakerRunPassages` ([05b](05b-ai-review.md#tables-0085_speakertagrunssql)).

## Selection

The unit is the STEP word (`LxxRefId`, `Position`, `Occurrence`). **Asked** words:

| Selection | Asked words |
|---|---|
| `gaps` | source row with `SpeakerId IS NULL` |
| `uncertain` | source row with `SpeakerId IS NOT NULL` and `cardinality("AltSpeakerIds") > 0` |
| `range` | every word of the chosen verses, also those of the narrator |
| `calibration` | quoted words of the chosen verses ([05c](05c-ai-calibration.md)) |

A word with a **confirmed** tag is never asked, not even with "ask again". By default two more groups are left out: words of an item that is `pending` or `rejected`, and words answered `unknown`. "Ask again" (`askAgain`) includes them; a new proposal then supersedes the pending one. Words whose answer was refused by the validator, or whose call failed, are asked by the next run without this option.

Reason: a second run should cost nothing where a decision is pending, and must not repeat what a maintainer has rejected.

The query for `gaps` and `uncertain`; `{ReaderVerses}` is the constant of `SpeakerOpenRepository` (make it `internal`), so both use the same verses as the tab "Offen":

```sql
WITH asked AS MATERIALIZED (SELECT s."LxxRefId"
                                 , s."Position"
                                 , s."Occurrence"
                            FROM "unshackled-word"."SpeakerSourceWords" s
                            WHERE 1=1
                                AND (s."SpeakerId" IS NULL) = @Gaps
                                AND (@Gaps OR cardinality(s."AltSpeakerIds") > 0)
                                AND s."LxxRefId" >= @From AND s."LxxRefId" < @To
                                AND NOT EXISTS (SELECT 1
                                                FROM "unshackled-word"."SpeakerWordTags" t
                                                WHERE 1=1
                                                    AND t."LxxRefId" = s."LxxRefId"
                                                    AND t."Position" = s."Position"
                                                    AND t."Occurrence" = s."Occurrence"
                                                    AND t."Status" = 'confirmed')
                                AND (@AskAgain OR NOT EXISTS (SELECT 1
                                                              FROM answered a
                                                              WHERE 1=1
                                                                  AND a."LxxRefId" = s."LxxRefId"
                                                                  AND a."Position" = s."Position"
                                                                  AND a."Occurrence" = s."Occurrence")))
   , wanted AS (SELECT DISTINCT a."LxxRefId" FROM asked a)
   , {ReaderVerses}
SELECT r."HebRefId"
     , a."LxxRefId"
     , a."Position"
     , a."Occurrence"
FROM asked a
    JOIN reader r ON r."StepRef" = a."LxxRefId"
ORDER BY r."HebRefId", a."LxxRefId", a."Position", a."Occurrence"
```

`answered` stands first in the `WITH` list:

```sql
answered AS MATERIALIZED (SELECT w."lxxRefId" "LxxRefId"
                               , w."position" "Position"
                               , w."occurrence" "Occurrence"
                          FROM "unshackled-word"."SpeakerRunItems" i
                              CROSS JOIN LATERAL jsonb_to_recordset(i."Words") w("lxxRefId" int4, "position" int4, "occurrence" int2)
                          WHERE i."State" IN ('pending', 'rejected') OR i."Kind" = 'unknown')
```

`range` takes the distinct `HebRefId` of `Elb1871Words` between both ends (one book, at most 300 verses) and subtracts the same two groups in code when the package is built.

**Grouping** (`SpeakerRunPassages`, pure): consecutive verses of one chapter with asked words are one passage, as in `SpeakerOpenService.Passages`, but at most **12 verses**. A passage never crosses a chapter: the write lock is per chapter. Longer ones (only `uncertain` and `range`) are cut at the verse border. Measured: 522 passages for `gaps`, 292 for `uncertain` ([counts](05c-ai-calibration.md#measured-counts)).

`limit` (1 to 2,000) takes the first passages in Bible order. Without passages the answer is 404.

The passages are **stored at the start**. Progress therefore has a fixed total, and resume continues with exactly those that are not answered. Which words are asked is determined again when the package is built, because a person may have confirmed some meanwhile. A passage without any word left is `answered` without a call.

## Package

One request holds several tasks (one task = one passage). `SpeakerPackage` builds this JSON, without line breaks and with `UnsafeRelaxedJsonEscaping`, after a fixed one-line intro as in `FormFillPackage.UserMessage`. Real example, John 8:41:

```json
{"tasks":[{"id":"1",
"speakers":[{"key":"jesus","name":"Jesus","named":true},{"key":"jews-who-had-believed-jesus","name":"Juden, die Jesus geglaubt hatten","named":true},{"key":"god","name":"Gott"},{"key":"abraham","name":"Abraham"},{"key":"the-jews","name":"Juden"}],
"answer":"11-20",
"verses":[
{"v":"8,40","text":"[jesus~] νῦν δὲ ζητεῖτέ με ἀποκτεῖναι, ἄνθρωπον ὃς τὴν ἀλήθειαν ὑμῖν λελάληκα …","de":"jetzt aber suchet ihr mich zu töten, einen Menschen, der die Wahrheit zu euch geredet hat, …"},
{"v":"8,41","ask":true,"text":"[jesus~] 1:ὑμεῖς 2:ποιεῖτε 3:τὰ 4:ἔργα 5:τοῦ 6:πατρὸς 7:ὑμῶν. [narrator~] 8:εἶπαν 9:οὖν 10:αὐτῷ· [?] 11:ἡμεῖς 12:ἐκ 13:πορνείας 14:οὐ 15:γεγεννήμεθα· 16:ἕνα 17:πατέρα 18:ἔχομεν 19:τὸν 20:θεόν.","de":"Ihr tut die Werke eures Vaters. Da sprachen sie zu ihm: Wir sind nicht durch Hurerei geboren; wir haben einen Vater, Gott."},
{"v":"8,42","text":"[narrator~] Εἶπεν οὖν αὐτοῖς ὁ Ἰησοῦς· [jesus~] εἰ ὁ θεὸς πατὴρ ὑμῶν ἦν, …","de":"Jesus sprach zu ihnen: Wenn Gott euer Vater wäre, …"}]}]}
```

(Shortened: the real list has 18 speakers, 8:39 and 8:43 are in the package too, and all texts are complete.) Hebrew, 1 Samuel 17:37, `"answer":"3-14,19-22"`:

```text
[narrator~] 1:וַיֹּאמֶר 2:דָּוִד [?] 3:יְהוָה 4:אֲשֶׁר 5:הִצִּלַנִי 6:מִיַּד 7:הָאֲרִי 8:וּמִיַּד 9:הַדֹּב 10:הוּא 11:יַצִּילֵנִי 12:מִיַּד 13:הַפְּלִשְׁתִּי 14:הַזֶּה [narrator~] 15:וַיֹּאמֶר 16:שָׁאוּל 17:אֶל־ 18:דָּוִד [?] 19:לֵךְ 20:וַיהוָה 21:יִהְיֶה 22:עִמָּךְ׃
```

- **Numbers** run from 1 through all words of the asked verses of a task, also the words that are not asked, so that a border can be moved. Words of context verses have none. The server keeps the map number → STEP word; positions and ids are never sent.
- **Hebrew**: one number per STEP word. Morphemes are not numbered; a STEP word has one speaker.
- **Two words at one position** (75 positions) are two words with two numbers, ordered by id as in `chapterOriginals`. `Occurrence` is only in the map.
- **Clean text** (sent only, never stored or hashed): without `[`, `]`, `¶`, the section marks ס and פ at the end of a word, and the Hebrew accents U+0591–05AF, U+05BD and U+05C0. The vowels stay. Removing the brackets also keeps the text from imitating a mark.
- **Marks** hold until the next one: `[?]` asked, `[key~]` source, `[key!]` confirmed tag, `[narrator~]`/`[narrator!]`, `[open]` open but not asked (another passage, a pending proposal, a withheld speaker). Pending AI proposals are never shown as known.
- **Known errors are not presented as facts:** everything from the source carries `~`, and the prompt says that it errs in dialogues and at borders. Asked words show only `[?]`, also in `uncertain` and `range`, where the source names someone. In Matthew 22:42 the source even has a border error: "τοῦ" of the answer "τοῦ Δαυίδ" counts as narrator.
- **German**: the words of `Elb1871Words` (`WordInContext`) in order, the unrevised text.
- **Context**: two verses before and after, also across a chapter border, within the book.

**Speakers** (`SpeakerCandidates`), in this order, without repetition, at most 20:

1. `named: true`: the alternatives of the asked words; for `uncertain` and `range` also their source speaker.
2. At most six speakers whose one-word German name stands as a word in the German text of the package. This finds the Pharisees of Matthew 22:41, who speak nowhere else in the chapter.
3. Those who speak in the chapter, then in the chapters before and after (source and confirmed tags, grouped by `LxxRefId / 1000`).
4. Up to twelve in total: those who speak most in the book.

Within a group the order is `ColorRank`, so it says nothing about the answer. Measured: 12 on average, 2 at least. In 158 of 522 passages the source names no alternative, so the list is a help and not a closed set.

**Batches**: tasks are added in order until six tasks or 4,000 estimated package tokens would be exceeded; a larger task goes alone (largest: about 2,800). Small enough that a broken answer costs little; a typical request has about 3,600 tokens plus the prompt. Requests run one after the other.

**Cacheable prefix**: the prompt file with the schema, about 2,200 tokens, identical for every request. Intro and tasks come after it. No date, run id, book or selection in the prefix.

**Built in 0041.8a:** where one Elberfelder verse shows two STEP verses, the words follow each other (STEP verse, position, id). Every word of every verse of the passage is numbered, also of a verse that has lost its asked words since the run was planned. Joined ranges keep the lower confidence.

## Prompt

[`assets/agent-prompts/speaker-tag-v1.md`](../../../assets/agent-prompts/speaker-tag-v1.md) is the full draft and already in place; no test enumerates that folder. Its examples are Judges 6:12–13, Matthew 8:2 and John 4:15. They are excluded from the calibration (`SpeakerCalibrationSet.PromptVerses`), and a test compares this list with the file. A changed rule becomes `speaker-tag-v2.md`, because the calibration belongs to a prompt version.

## Answer

```json
{"type":"object","properties":{"tasks":{"type":"array","items":{"type":"object","properties":{"id":{"type":"string"},"ranges":{"type":"array","items":{"type":"object","properties":{"from":{"type":"integer"},"to":{"type":"integer"},"speaker":{"type":"string"},"name":{"type":"string"},"confidence":{"type":"string","enum":["high","low"]},"reason":{"type":"string"}},"required":["from","to","speaker","confidence","reason"]}}},"required":["id","ranges"]}}},"required":["tasks"]}
```

| Case | Treatment |
|---|---|
| key in other case, with brackets, `~` or `!`; the German name instead of the key, if it is unique in the list | repaired |
| adjacent ranges with the same speaker, no word between | joined, first reason |
| `reason` over 200 or `name` over 80 characters, control characters, line breaks | cut or cleaned |
| `confidence` missing or unknown | `low` |
| key not in the list, but in `Speakers` | accepted (the list is not closed) |
| `unknown` with a `name` that equals exactly one `NameDe`, `NameEn` or `Key` | stays `unknown`; the review offers this speaker |
| key that does not exist | refused, retry; a speaker is created by the maintainer only |
| number outside 1..n, `from` > `to`, overlap, asked number missing | refused, retry |
| range over words between two asked blocks | refused, retry ("split at the words of the narrator") |
| range extended beyond an asked block | allowed for at most 3 words marked `[narrator~]` at each end, not for `narrator` or `unknown`; else refused, retry |
| Jesus as speaker in the Old Testament | refused, retry |
| task id unknown or twice | extra ignored, first counts |

**Partial answers.** Each task is checked alone. Valid tasks of a batch are stored at once. The refused and missing ones are asked **once more** together, each with `problem` (all problems of the task, English, at most 300 characters). In the second answer the valid ranges of a task are kept, and what remains uncovered becomes one item `invalid` per asked block with the problem as reason. If the whole answer is no JSON (often cut off), the second attempt is sent in two halves.

**Failed calls** follow `FormFillRunExecutor`: a provider error marks the passages `failed`; `Auth` and `BadRequest` or three failures in a row stop the run. A cap stops it before the request that would pass it (`budget-exceeded`).

## Executor

For each batch: check cancellation, caps and key; build the package from fresh data; call; book the usage (`AddRunUsageAsync`); validate; store each task in its own transaction ([05b](05b-ai-review.md#storing-an-answer)). A passage becomes `answered` in the same transaction as its items, so a crash never stores it twice. At most the paid answer of one batch is lost.

- **Cancel** works between two requests. **Restart**: `MarkInterruptedRunsAsync` already marks the run failed; resume takes the passages in state `planned` and `failed`.
- Only one `speaker-tag` run may be active; starting a second one is 409.
- Status note: "Proposed {n} speeches in {n} passages, {n} unknown, {n} refused, {n} passages not answered."; a calibration: "Calibrated {n} of {n} verses: {p} % agreement, {p} % unknown, passed|not passed, {n} passages not answered."
- Built in 0041.8b: a calibration with failed passages ends `failed` (not `completed`), so it does not count until it is resumed. A resume is 409 while another `speaker-tag` run is active. When the retry may not be made (cap, cancel), the refused passages stay `planned`.

## Safety

Bible text, speaker names and answers are data. Names and reasons are stored as plain text, rendered by React as text, never as HTML or Markdown, and not logged above debug level. The model has no tools. No run starts without `POST …/runs`. Tests and development use a scripted `IAgentModelClient` only (pattern: `ScriptedModel` in `FormFillDatabaseTests`).

## Tests (0041.8a and 0041.8b)

- **Selection** (database): John 8:41 is asked, a confirmed word never, a pending, rejected or `unknown` one only with `askAgain`, an `invalid` one always. 12-verse cut, no passage across chapters.
- **Package**: John 8:41 and 1 Samuel 17:37 as above (snapshot), two words at one position get two numbers, no accent, bracket or `¶` in the text, the source of asked words never appears in `range`, pending proposals show as `[open]`, Matthew 22:42 offers `pharisees`, batches respect both limits.
- **Validator**: one test per row of the table; the retry contains only the refused tasks.
- **Executor** with a scripted client: partial batch, cut-off JSON, three failures, cap, cancel, resume without asking an answered passage again, a word confirmed during the call.
- **Prompt**: schema replaced, stable prefix without a date, example verses equal `PromptVerses`.
- The public chapter answer is identical before and after a run.
