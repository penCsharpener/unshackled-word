# 0037 · Decisions

## Maintainer (interview 2026-12-18)

- **Menu "Grammatik"** next to Vokabeln and Lernen; public page, like the other read-only study tools.
- **Greek and Hebrew/Aramaic.** German Elb1871 is not part of this roadmap.
- **LXX forms from proposed tags are shown, marked as proposed.** They show what the tagger made of a lemma and help to spot wrong tags. Confirmed and proposed must not double the table's columns (see [03-data-model.md](03-data-model.md) for the alternatives).
- **Cell content:** surface form(s), click opens the verse list, German gloss of the form.
- **Refresh:** maintainer button plus SeedDb step; LXX tag changes refresh the affected lemma.
- **Maintainers can add unattested forms** (2026-12-18), e.g. λύομεν for λύω, because textbooks list them. They are shown marked "ergänzt", without a count and without verses, and a display switch hides them.
- **The data-model design is reviewed by the maintainer before implementation** (2026-12-18), together with the [click dummy](click-dummy.html).

- **AI-proposed added forms (2026-12-19):** AI may propose forms for empty slots (agent mode `form-fill`, rows 0037.10–0037.12, extra rows in this roadmap). Proposals are invisible to readers until a maintainer confirms them; they go into the seed flagged as proposals. Full rule-generated paradigms stay out of scope: the AI fills chosen tables of chosen lemmas, a maintainer reviews every form. A slot a form-fill run answered "no such form" (`null`) is not asked again by later runs unless the maintainer sets the re-ask option, which also re-asks slots with a rejected addition (0.22.26).

## Plan decisions (open for review)

- **Long, narrow table; status is a row attribute.** A form found both confirmed and proposed in the LXX is two rows with their own counts, not two column sets. One table for all parts of speech; the layout per part of speech is application code, not schema ([03-data-model.md](03-data-model.md)).
- **The curated table is derived data**, rebuilt from `StepGreekWords`, `StepHebrewWords` and `LxxWordTags`; it is never part of the repo seed. Only the German glosses are content (seeded, reviewed).
- **A paradigm belongs to a lemma group, not to one disambiguated Strong's.** STEP splits verbs by meaning: קוּם appears as H6965B (arise, 173 Qal), H6965H, H6965I (49 Hiphil), H6965J, H6965K, and H6965A is a proper name. Variants with the same base number, the same lemma text and the same part of speech form one group (`LemmaKey` = base number + lemma, e.g. `H6965 קוּם`). The page can narrow to one variant (chip row), the default shows the whole verb.
- **Hebrew uses the root segment only.** The grammar code `Hc/Vqw3mp` becomes `Vqw3mp` (`HebrewMorphologyDecoder(...).Root`), the form is the matching segment of `HebrewNormalised` (`וַ/יֵּלֵֽדוּ` → `יֵּלֵֽדוּ`), cantillation removed, vowels kept. Pronominal suffixes stay part of the form and are a key (`Suffix` = `3ms`) so suffixed forms get their own table.
- **Spelling variants are grouped by a normalized key** (lowercase, grave → acute, no punctuation/¶, Hebrew without accents); the most frequent spelling is displayed, the others listed in the cell's detail.
- **The backend builds the layout.** `ParadigmLayoutBuilder` (Application) turns a lemma's rows into sections → tables → row/column keys → cells; the frontend renders one generic table component with labels from `de.ts`/`en.ts`. Grammar knowledge (which rows exist, their order) stays in C# and is unit-tested; the frontend stays dumb.
- **Greek finite verbs: one table per mood × voice, tenses as columns** (only tenses found), rows 1sg…3pl. A "je Tempus" view (one small table per tense, the layout of the request) is a frontend toggle on the same data; below `md` the compact table falls back to it. Participles decline by case × gender × number (no person): one table per tense × voice.
- **Robinson deponents follow the decoder** (as in 0029): `D` → Medium, `O` → Passiv, `E`/`N` → "Medium oder Passiv", with a small "(dep.)" note in the table title.
- **German glosses are per lemma group × code** (not per spelling or corpus), proposed by an AI run (new agent mode `form-gloss`), confirmed by a maintainer. Public sees only confirmed glosses; maintainers see proposals marked. A wrong gloss teaches wrong German at scale, unlike a flagged LXX form, which shows the source data as it is.
- **Verse list on click** reuses the occurrences readers: NT via `strongsOccurrences` with `grammar=Code:…`, OT the same on the Hebrew side, LXX via `LxxWordTags`; one new endpoint fronts the three.
- **Added forms are content, stored apart from the derived table.** `LemmaFormAdditions` (keyed by `LemmaKey`, code, suffix, form key) survives every rebuild and goes into the repo seed; the rebuild copies its rows into `LemmaForms` as `Corpus = added`, `Occurrences = 0`, so the layout builder and the "Datenzeilen" need no second source. An addition that equals an attested form (same code and form key) is refused on save; one that becomes attested later (LXX tagging) is listed by the rebuild and in data quality, and stays until a maintainer removes it.
- **Adding works from the table:** in maintainer view every empty cell has a "+" that opens the add dialog with the cell's code fixed; "+ Form ergänzen" per section allows any code (also a tense or stem that has no column yet). The code is checked against the lemma's part of speech and the decoder; the form must be letters of the language.
- **Numbering:** version 0.22.0 at the start, migrations 0067 (forms), 0068 (added forms) and 0069 (glosses).

## Findings in the code

- `MorphologyKeys` (Domain/Models/Grammar) already has every key a paradigm needs except the Hebrew suffix PGN and the "paradigm group"; `MorphologyCodeIndex` (Infrastructure/GrammarSearch) decodes and caches all distinct codes.
- `TextField` already has autocomplete (`suggestions`, `SuggestionList`, roadmap 0029.3f): the lemma picker needs no new component.
- `StepGreekWords.Greek` carries punctuation (`λῦσαι.¶`, `λυθήσεται,`); `StepHebrewWords.HebrewNormalised` carries the segments with `/` (145,688 words have prefixes or suffixes).
- Background rebuilds with an advisory lock exist for verse similarity (`api/maintainer/verse-similarity/rebuild`); the forms rebuild follows that pattern.
- Header nav entries live in `components/AppShell.tsx` (`nav.vocab`, `nav.learn`).
