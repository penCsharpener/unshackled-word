# 0043 · Measurements (2026-12-27)

Throwaway script over the pinned `macula-hebrew.tsv` and the dev database. 0043.2 repeats the numbers in C#.

## Coverage of the columns

| | Count |
|---|---|
| Morphemes | 475,911 |
| with `greek` | 374,972 (79 %) |
| with `greekstrong` | 323,362 (68 %); never without `greek` |
| Words | 305,517 |
| with at least one Greek cell | 268,699 (88 %) |

- `om` (the object marker אֵת) has no equivalent, nouns 84 %, verbs 89 %, prepositions 66 %.
- Of nouns, verbs and adjectives, most books have 80–96 %. Weak are Esther (63 %), Daniel (66 %), Job (74 %), Lamentations (76 %) and Isaiah (77 %).
- 248,671 words have a content morpheme (noun, verb, adjective, adverb, number), all but 9 of them exactly one.

## Broken spellings

- **χ is written as ξ.** ἀρχῇ is `ἀρξῇ` in all its forms, אַחְאָב is `αξααβ`. Real ξ looks the same, so the cell alone cannot be repaired.
- **6,230 cells hold only `’’`**, 345 others hold signs: `^^^`, `{δ}`, `{..πἐν}`, `‐‐+`, `{%}`, `)ιησοῦς`. They are not words.
- Names have neither accents nor, mostly, a Strong's number (`μωαβ`, `ιωναθαν`).

These signs look like the notation of the CATSS parallel Hebrew/Greek text in Beta Code, converted letter by letter. This is an inference, not a documented fact; see [06-risks.md](06-risks.md).

## Match with Swete

Forms compared without accents, final sigma folded, ξ and χ treated as equal, inside the LXX verse of the aligned STEP word:

| Result | Cells |
|---|---|
| Exactly one such form in the verse and in the MACULA verse (`word`) | 247,977 |
| Form occurs at least as often in Swete as in MACULA (`form`) | 95,898 |
| Form missing in Swete, or fewer times than in MACULA | 19,540 |

The remaining cells hold no word, or have no STEP word or no LXX verse. Counted over the 248,671 words with a content morpheme, its equivalent is `word` for 170,265 (68 %) and `form` for another 20,996 (8 %).

Daniel: 5,193 of 5,273 forms occur in the Old Greek, 3,348 of 5,293 in Theodotion.

## Quality

- **Against our links:** 28 LXX words have confirmed links, 22 also a `word` match, and all 22 agree. This is far too few to prove anything.
- **Against our tags** (almost all of them unconfirmed `nt-form` proposals): 116,714 of 129,021 comparable words have the same Strong's number. Nearly all differences are a matter of numbering: the source uses the old numbers for inflected forms (σου = 4675, ἔσται = 2071), STEP the number of the lemma (G4771, G1510). Without pronouns and εἰμί, 1,661 differences (1.3 %) remain, many of the same kind (τοῦτον, μία).
- **The source itself has errors.** In Jer 32:1 צִדְקִיָּהוּ has `βασιλεῖ` and מֶלֶךְ has `σεδεκια`: the two are swapped. Both words are unique in the verse, so our match cannot notice it.
- **The sums are plausible:** מֶלֶךְ → 935 βασιλεύς in 2,115 of 2,188 cases, חֶסֶד → 1656 ἔλεος in 141 of 157, תּוֹרָה → 3551 νόμος in 188 of 192. Of 162,704 content pairs, 8,623 (5 %) occur only once in the Old Testament; errors like Jer 32:1 are to be expected there first.

## Repeated in C# (0043.2, `lxx-equivalents-check`)

Coverage, `word` (247,977), missing (19,540) and content words with level `word` (170,265) are the same as above. Differences:

| | Above | C# | Why |
|---|---|---|---|
| Cells `form` | 95,898 | 94,067 | The rule also asks for the same spelling; 1,831 cells are `ambiguous` (94,067 + 1,831 = 95,898). |
| Content words `form` | 20,996 | 20,558 | The same 438 words. |
| Comparable with our tags | 129,021 | 129,814 | Not explained: the script is gone; no tag is newer than the measurement. |
| Same Strong's number, raw | 116,714 | 117,462 | As the row above (90.5 % both times). |

- Cells without a word (empty or signs): 107,514. Cells without STEP word or LXX verse: 4,982.
- All 304,598 numbers of certain results are in TBESG, so none becomes NULL today.
- With `LxxStrongsFormNumbers`, 129,207 of 129,814 (99.5 %) have the number of our tag. The other 607 are numbers STEP itself uses (ἐρῶ 2046 against ἐρέω 4483, εἴδω 1492 against οἶδα 6063, σωτήριον against σωτηρία) or cases not mapped on purpose (ἦ, παρεμβάλλω, κατοικίζω).
- The table follows the number STEP gives the word, so μου, ἡμῶν and their like get G3165 (as in the NT), ἐμοῦ and ἐμέ G1473.

## Error rate of the sample

**The maintainer's hand check is open** (postponed on 2026-12-28). File: `temp/lxx/lxx-equivalents-sample.tsv` (200 `word` matches, seed 43, drawn over all cells, so small books may be missing). Column `Ok (j/n)`. A filled file is not overwritten.

**AI pre-check (2026-12-28): the judgement of an AI model, not of the maintainer.** `temp/lxx/lxx-equivalents-sample.ai-check.tsv`, the sample of 0043.2:

| | Count |
|---|---|
| right (`j`) | 186 |
| wrong (`n`) | 9 (4.5 %) |
| unsure | 5 |

- Largest group, 6 of the 14 `n`/unsure: a Greek article matched to a Hebrew preposition, suffix or noun (Lev 9:17 כַּף → τὰς, which only belongs to χεῖρας). Hence the article rule.
- Of these 200, the article rule drops 7: the 6 above and one right match (Lev 13:7 לְ → τοῦ). Of the other 193, 5 are wrong (2.6 %) and 3 unsure. This is the same sample counted again, not a new check.
- The rule and the new alignment changed the set the sample is drawn from, so the tick list now holds 200 other matches (one in common). The hand check uses the new list.

## After the article rule and the import (0043.3)

`lxx-equivalents-check` on the dev database. The step `macula` had not run there since the aligner fix of 0.26.4, so the numbers above came from an outdated alignment; this run brought 5,276 more morphemes to their STEP word (5,274 had none, 2 had another). Both effects apart:

| | 0043.2 | + article rule | + current alignment |
|---|---|---|---|
| `word` | 247,977 | 241,982 | **244,665** |
| `form` | 94,067 | 89,499 | **90,157** |
| foreign article (dropped) | – | 10,563 | **10,689** |
| ambiguous | 1,831 | 1,831 | **1,856** |
| missing in Swete | 19,540 | 19,540 | **19,905** |
| without STEP word or LXX verse | 4,982 | 4,982 | **1,125** |
| without a word | 107,514 | 107,514 | **107,514** |
| content words `word` | 170,265 | 168,998 | **170,865** |
| content words `form` | 20,558 | 19,640 | **19,812** |

- `LxxStrongs` is set for 296,967 morphemes, none of the numbers is unknown. Of 129,592 words comparable with our tags, 117,051 have the same number as delivered and 128,984 (99.5 %) after `LxxStrongsFormNumbers`.
- The accent separates article and relative: the 20 results left with G3588 on a morpheme other than the article are relative or interrogative (αἳ, ὃ, ἣ, οἳ).
- **Not covered by the rule:** the opposite case. 1,063 of 18,111 results of the Hebrew article are another Greek word (καί 238, εἰς 89, ἐπί 58, βασιλεύς 28).
- **Headings:** Swete prints the opening of a book in unaccented capitals, so Gen 1:1 gives ΕΝ ΑΡΧΗ, not ἐν ἀρχῇ ([07](07-open-questions.md)).
