# 0041 · Editing and AI

## Editor

Verse action "Sprecher bearbeiten", in "Fließtext" only. The chapter stays readable; the editor works on original words and shows the German text beside them.

1. Click the first and the last word of a speech. The range may span several verses of the chapter.
2. Choose the speaker: first those of the chapter, then a search over all. "Erzähler" means that nobody speaks. Maintainers can create a speaker (names in both languages, key derived, next free `ColorRank`).
3. Preview in the reader colours, then "Speichern" (maintainer) or "Vorschlag senden" (user).

"Auf Quelle zurücksetzen" deletes our tags of the range. Saving the same speaker as the source writes nothing, except where the source names alternatives: there it settles the question, and the word is no longer uncertain.

Endpoints: `PUT api/speakers/tags` (range and speaker; 202 with a suggestion for users), `DELETE api/speakers/tags`, `GET/POST api/speakers`. Every write goes to `SpeakerTagAudit`. Suggestions copy the TSK pattern: one pending suggestion per user and range, accept, reject with a reason, refused as stale when the range has changed meanwhile.

## AI run, mode `speaker-tag`

Own executor and prompt `assets/agent-prompts/speaker-tag-v1.md`, with the existing profiles, personal keys, estimate and cost cap.

| Selection | Content | Size |
|---|---|---|
| `gaps` (default) | quoted words without a speaker | about 250 verses |
| `uncertain` | words with alternatives in the source | 23,991 words and morphemes, prophets |
| `range` | a chosen passage, everything decided anew | as chosen |

- **Package**: the verses of one gap with two verses before and after, numbered original words, the German text, the known speakers around it, and as candidates the speakers of the chapter plus those Glyssen names for the verse.
- **Answer**: ranges of word numbers with a speaker key, `narrator` or `unknown`, and a short reason. For `unknown`, nothing is stored but the report lists it.
- **Validator**: numbers exist, ranges do not overlap, every asked word is answered, the key exists. An unknown name is refused; the maintainer creates the speaker first.
- **Result**: rows in `SpeakerWordTags` with `Status = 'proposed'`, never over a confirmed tag.

**Calibration before the first real run:** the same mode on 100 verses with speakers that are certain in the source, the speakers withheld. The report shows the share of matching words. Below 95 % the prompt or model is changed before money goes into the gaps. The calibration stores no tags.

## Review (`/edit/speakers`, Admin/Maintainer)

- "KI-Vorschläge": per passage the text in colours before and after, reason, accept, change, reject, several at once.
- "Vorschläge": suggestions of users.
- "Offen": passages still without a speaker, tags whose word no longer matches, and the counts of the import report.
