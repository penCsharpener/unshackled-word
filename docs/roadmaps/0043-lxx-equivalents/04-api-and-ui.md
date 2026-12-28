# 0043 · API and UI

New components are proposals. They are discussed in chat before they are built and entered in `Components.md` afterwards. All texts in German and English.

## Access

**Until the maintainer's hand check of the sample is done, `Admin`/`Maintainer` only** ([02](02-decisions.md)). This holds for everything below:

- New endpoints require the role. New fields in public responses (`lxx`, `maculaHebrewWordIds`) are filled only for these roles and omitted for everyone else, on the server and not only in the UI. A response that differs by role must not come from a cache shared with other callers.
- The UI shows line, marks, footer and section only when the data is there. For everyone else the app looks as without MACULA.
- The check sits in one place, so that opening it to the public later is one change: `MaySeeLxxEquivalents` in `Auth/AuthSupport.cs`. The browser keeps word details of maintainers under a key of their own (`useWordDetail`), so they do not outlive a logout.

## Attribution

Wherever MACULA equivalents are visible: "Zuordnung: MACULA, nicht von uns geprüft" (short form in the word detail, footer in the panel). The About page names the use next to the existing entry "MACULA Hebrew Linguistic Datasets" (CC BY 4.0) and says that the data was changed: matched with Swete, uncertain results left out.

## Word detail

`OriginalReadingResponse` (`GET elberfelder/wordDetail/wordId/{id}`, revision variant included) gets `lxx`, omitted when empty:

```json
"lxx": { "source": "macula", "items": [
  { "original": "בְּ", "greek": "ΕΝ", "strongs": "G1722", "lxxWordId": 1, "ref": "Gen.1:1" },
  { "original": "רֵאשִׁית", "greek": "ΑΡΧΗ", "strongs": "G0746", "lxxWordId": 2, "ref": "Gen.1:1" }] }
```

- One item per morpheme with a result, in Hebrew order. `source` is `macula` or `confirmed`; confirmed links have no `original`, because they are per word.
- `greek` is Swete's spelling without punctuation, capitals included ([02](02-decisions.md#given)).
- `lxxWordId` only for level `word`.
- `ref` is left out when it is not certain which of several LXX verses a `form` result stands in (20 verse keys). `refDiffers` (true or omitted) says that its number is not that of the Elberfelder verse.
- Without imported MACULA tokens confirmed links are not returned either, so the detail looks as before there.
- Confirmed links of a Daniel word in both text forms: only the Old Greek ones.
- Shown as a line "Septuaginta" after part of speech and form: the Greek words in `font-original` with `lang="grc"`, each linked to its Strong's page when `strongs` is set, then the Rahlfs reference if it differs from the verse, then the origin.
- **Nothing found: no line.** Never "nicht übersetzt": a gap can come from the source, from Swete or from our rule.
- In the peek of the bottom sheet (`view="summary"`) the line is left out.

Component: **`LxxEquivalentLine`** (props `items`, `source`; built in 0043.4f), used by `WordDetail` only.

## LXX panel

`LxxWordResponse` gets `maculaHebrewWordIds` (level `word` only, omitted when a confirmed link takes precedence). `hebrewWordIds` keeps its meaning.

- `lxxHebrewWordIds` in `lib/bible/lxx.ts` returns the union for the hover marks. Speaker colours keep reading `hebrewWordIds` only.
- Reverse direction: the open or hovered German word marks its LXX words. The ids are already in the chapter response, inverted once per chapter with `useMemo`; each word subscribes to its own mark in `WordSelectionStore` as the Hebrew words do.
- Works the same in the side column, the bottom sheet and the panels of the book view.
- `lxxWordsOfHebrew` inverts them for the shown Daniel form and returns nothing unless a shown word has a link from MACULA. So the server alone decides who gets marks on Greek words, and an anonymous reader sees none at our confirmed links either.
- Words that render the same Hebrew word are marked together: hovering ΑΡΧΗ also marks ΕΝ.
- Greek words on the pages of the book view (Septuagint chosen as page text) get no marks; only the panels do.
- The footer (`MaculaFooter`) names MACULA only when the shown words of the chapter have such links.
- The browser keeps the LXX chapter of maintainers under a key of its own and asks for it only when the session is known.

## Strong's page

`GET elberfelder/strongsEquivalents/{strongs}`, `Admin`/`Maintainer` for now (see [Access](#access)), later public and rate-limited like other reads:

- **Hebrew number:** Greek numbers with lemma, gloss, count and verse count, most frequent first. Plus `withoutStrongs` (certain form, no number) and `withoutResult` (nothing certain), so that the counts add up to the occurrences.
- **Greek number:** the same the other way round, Hebrew numbers from `StepHebrewWords.RootDisambiguatedStrongsInstance`.
- Counted are the content morphemes only (class `noun`, `verb`, `adj`, `adv`, `num`), one per word. Prefixes, articles and pronouns are left out in both directions; a page for such a word shows no section.
- Live query over the existing Strong's index and the new partial index, no statistics table. If G2316 or H3068 takes longer than 300 ms, a derived table filled by the matching step replaces it.
- "Such a word": fewer than half of its places are content morphemes (עַל, ἐν). MACULA classes a few places of a preposition as noun or adverb; they alone would give a misleading list.
- `occurrenceCount`, `withoutStrongs` and `withoutResult` are there for a Hebrew number only. For a Greek one the total is unknown, because most LXX words have no confirmed number. No `items` (also without MACULA or for an unknown number): nothing to show, status 200.
- A Greek number counts without its variant letter (G1093G = G1093), because MACULA has none. A number without a lexicon entry of its own gets only the lemma and gloss that all its variants share ("lord" of "lord: God" and "lord: master").
- A word with confirmed links to several Greek words counts the content word among them (from the confirmed tag's morphology). If several remain and MACULA's position does not decide, it counts as `withoutResult`.

Section "In der Septuaginta" (Hebrew) or "Steht im Alten Testament für" (Greek): word, gloss, count, bar as in the renderings. Pairs that occur once are folded under "n weitere, je einmal", because source errors gather there. Below the list: "Für n von m Stellen gibt es keine sichere Zuordnung."

Component: **`StrongsEquivalents`** (prop `strongs`; built in 0043.6f), a thin section around the existing `RankedBarList`, which needed no change. The percentage is the share of the places with a certain word and number.

## Review page `/edit/lxx`

Per LXX word the review response gets `maculaHebrewWordIds` (also next to a confirmed link) and `differsFromMacula` (true or omitted). A word differs when it has confirmed links and MACULA's Hebrew word is not among them. Not a difference: a word without confirmed links (proposed links and AI answers included), a word MACULA has nothing certain for, and further links of ours, because MACULA gives an LXX word one Hebrew word at most. The verb `lxx-equivalents-check` lists the same differences in `lxx-equivalents-links.tsv`.

A word whose own links differ from MACULA gets a neutral `StatusBadge` "MACULA anders" with the Hebrew word and the origin as title; it compares the stored links, so it goes when the corrected link is saved. A filter "Nur Abweichungen" narrows the list of verses. There is **no button that takes over the MACULA link**: `links.csv` is CC0, so a link there must be the maintainer's own decision ([07](07-open-questions.md)).
