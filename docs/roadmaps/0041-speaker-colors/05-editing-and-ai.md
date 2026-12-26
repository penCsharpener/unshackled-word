# 0041 · Editing and AI

## Editor

Verse action "Sprecher bearbeiten", in "Fließtext" only. The chapter stays readable; the editor works on original words and shows the German text beside them.

1. Click the first and the last word of a speech. "+ Vers davor" and "+ Vers danach" add verses, so the range may span several verses of the chapter. A third click starts anew.
2. Choose the speaker: first "Erzähler" (nobody speaks) and those of the chapter, then a search over all. Maintainers can create a speaker (names in both languages, key derived, next free `ColorRank`).
3. Preview in the reader colours, whatever the reader has chosen, then "Speichern" (maintainer) or "Vorschlag senden" (user). The editor stays open: a verse often has a second speech.

"Auf Quelle zurücksetzen" deletes our tags of the range. Saving the same speaker as the source writes nothing, except where the source names alternatives: there it settles the question, and the word is no longer uncertain.

### Structure

The editor stands below its verse in a `ReaderWide`, like `MappingEditor`. From 40rem of its own width the German text is beside the original words, below that under them. Selected words have `mark-same`, the two ends also a border.

| Part (`pages/chapter/speakers/`) | Task |
|---|---|
| `SpeakerEditor` (new) | Props `chapter`, `verse`, `role`, `onClose`. Holds the draft (`from`, `to`, `first`, `last`, `speaker`) and all requests; neither page nor reader words render while it is used. |
| `SpeakerVerse` (new, `memo`) | One verse: words as `Button`, German preview. Gets only its own part of the selection. |
| `SpeakerPicker` (new) | Props `speakers`, `value`, `onChange`, `canCreate`. Radio group of `Button` chips with `SpeakerName`, then `TextField` with `suggestions`. Also used by the review. |
| `VerseActions` | New action `onSpeakers`, shown to signed-in users; "Vorschlag offen" is a `StatusBadge` after the verse. |

- **Preview**: `PUT api/speakers/tags?dryRun=true` answers with the ranges as they would be, so the rules for German words exist only on the server. The original words are coloured at once in the browser.
- **States**: save is disabled until both words and a speaker are chosen. Loading and load error as in `MappingEditor`; a failed save stays in the editor with the draft (`FormError`); a changed range is reported with "Neu laden".
- **Texts** (`bible.speakers.edit.*`):

| Key | de | en |
|---|---|---|
| `title` / `action` | Sprecher bearbeiten / Sprecher in Vers {{verse}} bearbeiten | Edit speakers / Edit speakers in verse {{verse}} |
| `first` / `last` | Erstes Wort der Rede anklicken / Letztes Wort anklicken | Click the first word of the speech / Click the last word |
| `selection` / `again` | Auswahl: {{words}} / Neu wählen | Selection: {{words}} / Choose again |
| `before` / `after` | + Vers davor / + Vers danach | + Verse before / + Verse after |
| `who` / `narrator` | Wer spricht? / Erzähler | Who is speaking? / Narrator |
| `other` / `notFound` / `create` | Anderer Sprecher / Kein Sprecher gefunden. / Neu anlegen … | Another speaker / No speaker found. / Create … |
| `save` / `suggest` / `reset` | Speichern / Vorschlag senden / Auf Quelle zurücksetzen | Save / Send suggestion / Reset to source |
| `saved` | Gespeichert. Die nächste Rede kann gewählt werden. | Saved. You can choose the next speech. |
| `suggested` / `pending` | Vorschlag gesendet. / Vorschlag offen | Suggestion sent. / Suggestion pending |
| `stale` | Diese Stelle wurde inzwischen geändert. | This passage has been changed meanwhile. |

### Endpoints

Built in 0041.6, contracts in `Domain.WebApi/Speakers`:

- `PUT api/speakers/tags[?dryRun=true]`: `bibleBookId`, `chapter`, `from` and `to` (`verse`, `position`, `occurrence?`), either `speakerId` or `narrator: true`, `tagVersion?`, `level` (200). Answers with the chapter as `GET api/speakers/chapter`. Admin/Maintainer write; other logged-in users suggest (0041.7, below).
- `DELETE api/speakers/tags`: the same without speaker, with a JSON body. Restores the source.
- `GET api/speakers?q=&limit=` (login; `limit` 1..50, default 20) and `POST api/speakers` (Admin/Maintainer, `nameDe`, `nameEn`, 201; 409 when both names exist or before the step `speakers`).
- **Positions** are those of `chapterOriginals`. Where two words share a position, `occurrence` 0 or 1 picks one; without it `from` means the first and `to` the last. The `original` ranges of the chapter answer still omit a position whose two words differ.
- **Stale:** `tagVersion` is a hash of the confirmed tags of the chapter (not of the range, so the browser computes nothing). The editor sends the value of the answer it shows, omitted when there is none; a difference is 409. A `dryRun` answers with the stored version, not the previewed one.
- **Write rules:** where the source says the same and names no alternative, no tag is stored and an existing one is removed. Alternatives or an open speaker make the tag stay. Proposed rows are left alone.

## Built in 0041.6f

- `SpeakerEditor` has the further prop `level` (the reader's German level). Its draft logic is pure, in `lib/bible/speakerDraft.ts`. The action exists for Admin/Maintainer only; `role="user"` has no save path yet.
- The chapter answer got `originalShared` (`verse`, `position`, `occurrence`, `speakerId`, `alternatives`, `origin`): where two words share a position with different speakers, `original` has no range, so the editor could not show what it had saved. "Grundtext" colours these words too.
- Selected words keep `mark-same` and normal text colour; once a speaker is chosen the original word stands on a `surface` chip in its new colour (a coloured word on `mark-same` would not be readable).
- Each original word shows the German words linked to it below, as in the click dummy.
- "Auswahl: …" shows the first three and last two words of a long speech.
- Further texts `bible.speakers.edit.*`: `close`, `verse`, `hint`, `searchFailed`, `nameDe`, `nameEn`, `createSubmit`, `cancel`, `createFailed`, `resetDone`, `reload`, `failed`, `forbidden`, `previewFailed`, `loading`, `loadError`.
- Escape first clears the selection, then closes. Opening the editor closes the mapping editor.

Every write goes to `SpeakerTagAudit`. Suggestions copy the TSK pattern: one pending suggestion per user and range, accept, reject with a reason, refused as stale when the range has changed meanwhile.

## Built in 0041.7 (backend)

Contracts in `Domain.WebApi/Speakers/SpeakerProposalContracts.cs`.

- **Users** use the same `PUT`/`DELETE api/speakers/tags`: 202 `{ proposal }`; `?dryRun=true` previews. When nothing would change: 400, or, if the own pending suggestion has exactly this range, it is withdrawn (state `superseded`) and the answer is 200 with the chapter. No comment field (TSK suggestions have none).
- **Own:** `GET api/speakers/proposals/mine?bibleBookId=&chapter=` (both or none, newest first, at most 200).
- **Review** (`api/maintainer/speakers/…`): `GET proposals?page=&pageSize=` (pending first, superseded left out; per word `before`/`after`, `stale`), `GET proposals/{id}/preview?level=` (chapter before and after, pending only), `POST proposals/{id}/accept` (409 stale, 400 not pending, 404), `POST proposals/{id}/reject` (`reason` required, max 500), `GET open?bibleBookId=&page=&pageSize=`.
- **Stale** is a hash over the words of the range (word, source value, own tag); changes elsewhere in the chapter do not count. There is no forced accept.
- A rejected, accepted or stale suggestion stays in the lists. A deactivated user's suggestions stay, as in TSK.
- Audit action `proposal_accepted` (user = the maintainer); admin log `speaker_proposal_accepted`/`_rejected` (target = the author).
- "Offen": `passages` are consecutive verses with open words and no confirmed tag (with `candidates`), `staleTags` (`changed`/`gone`, at most 200), `report` from `SpeakerImportBooks`, empty until the step `speaker-source` ran once more.

## AI run, mode `speaker-tag`

Own executor and prompt `assets/agent-prompts/speaker-tag-v1.md`, with the existing profiles, personal keys, estimate and cost cap.

| Selection | Content | Size |
|---|---|---|
| `gaps` (default) | quoted words without a speaker, including the dialogue verses that 0041.3b leaves open | about 270 verses plus those of 0041.3b |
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

## Built in 0041.7f

- "Vorschlag offen" stands after every verse of a pending suggestion. In the editor, of each range only the newest own suggestion counts: pending, or rejected with its reason; a newer one hides an older rejection.
- "Nothing would change" is recognised by the message of the 400 (the API has no code for it). Further texts `bible.speakers.edit.*`: `withdrawn`, `nothing`, `rejected`, `own`, `ownRange`, `wantedReset`, `reason`.
- The comparison of a suggestion is opened by a button, so no preview is loaded before. It names the speaker at every change (`[Jesus]`), marks the suggested words and stands "Vorher" above "Nachher", each with original and German text side by side from `md`. Decided suggestions have no comparison (the preview endpoint answers pending ones only); they show the speakers before and after in words.
- The reason is typed in the row, not in a dialog.
- "Offen" groups the passages of a page (50) by book and has a book filter; the import counts are sums over all books or the chosen one, not a table per book.
- The link of "Offen" is `/bible/{book}/{chapter}?speakers={verse}#v{verse}`; it opens the editor for signed-in users only and leaves the book view like `?map=`.
- Stacking: the reader strip is at 12 and the word detail at 13, above an editor (11); a column head with an open menu rises to 12.
