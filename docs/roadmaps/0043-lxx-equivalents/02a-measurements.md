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
