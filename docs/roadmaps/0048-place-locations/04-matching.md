# 0048 · Matching

The dataset already links to STEP: 1,221 of its 1,342 places carry one or more STEP names (source `s3b25cf`, "TIPNR"), such as `Abana@2Ki.5.12`. STEP in turn names the OpenBible place. So nothing has to be matched by similar spelling.

## A match belongs to a verse

The two sources cut places differently. STEP's `Kanah@Jos.19.28-Jhn` covers a town in Asher and Cana in Galilee. Its one Babylon is seven places in the dataset. A match per place would therefore put some verses on the wrong spot. The importer matches each pair of STEP place and verse instead, and the reader sees a location only in verses that have such a match.

## Rule

For one STEP place and one of its verses:

1. **Candidates** are the dataset places linked by id (STEP name and first reference, without the range: `Dan@Gen.14.14-Amo` becomes `Dan@Gen.14.14`) or by name (STEP's column "OpenBible name" up to `=`, `_` read as a space, equals `friendly_id`). If the only id candidate contradicts the name, the STEP place is skipped.
2. **Verse:** exactly one candidate lists this verse.
3. **No rival:** no second STEP place claims the same dataset place in this verse.
4. **Name agrees:** the dataset name equals STEP's OpenBible name, or equals it or STEP's own name after removing the number at the end, the word "Mount" and everything that is not a letter.

Everything else is skipped and counted by reason.

## Measured result

| | Count |
|---|---|
| Pairs of STEP place and verse | 8,423 |
| Matched | 6,860 (81 %), in 4,634 verses |
| STEP places with at least one match | 949 of 1,006 |
| Dataset places used | 1,014 |
| Skipped: no candidate lists the verse | 1,082 |
| Skipped: no candidate at all | 211 |
| Skipped: names differ (rule 4), such as Ain and En-rimmon | 227 |
| Skipped: several candidates, rival claim or contradiction | 43 |

STEP lists 28 verses for Rome, the dataset shares 9 of them. The likely reason is that STEP also counts verses that name the people or only describe the place; this was not checked verse by verse.

An earlier idea, one match per place with at least 90 % common verses, gave only 749 places and lost Jerusalem, Rome, Babylon and Beersheba. With the rule above they match in 752, 9, 242 and 23 verses.

## Location certainty

| Class | Rule | Places |
|---|---|---|
| `secure` | best identification scores at least 500 of 1,000 and leads the next one by at least 300 | 614 |
| `disputed` | has a point, but not secure | 364 |
| `unknown` | no point | 17 |
| dropped | point from OpenStreetMap, see [03](03-source-and-licences.md) | 19 |

The secure places cover 5,896 of the 6,860 pairs. The score is the dataset's `time_total`, its measure for current scholarship. The dataset reads 500 as 50 % confidence; the lead of 300 is our own choice.

Kinds of point among the secure places: 368 points, 154 representative points of a region or river, 55 centres of a search area, 37 "somewhere in this settlement". 439 lie between 34 and 37° E and 29.3 and 33.8° N, 610 between 7 and 55° E and 22 and 46° N.

## How this was measured

A throwaway script compared the STEP file in `temp/SeedData/Step` with the dataset. Its 1,006 places equal the count in the dev database, which was read only. The counts are the target for the importer; small differences from reference parsing are fine, large ones are not. Nobody has checked matches by hand yet, see task 0048.2.

## Result of the importer (2027-01-02, dev database, rule version 1)

| | Script above | Importer |
|---|---|---|
| Pairs of STEP place and verse | 8,423 | 8,407 |
| Matched | 6,860 | 6,969, in 4,719 reader verses |
| STEP places with a match, dataset places | 949, 1,014 | 950, 1,017 |
| No candidate lists the verse, no candidate at all, names differ | 1,082, 211, 227 | 958, 208, 233 |
| Several candidates, rival claim, contradiction | 43 | 39 (19, 16, 4) |
| secure, disputed, unknown | 614, 364, 17 + 19 dropped | 618, 371, 17 + 11 dropped |

- The cause of the difference in "no candidate lists the verse" was not found; the script is not in the repository. The review (0048.6) checked the result with a second script: the STEP file gives the same 8,407 pairs, and the dataset lists the verse for each of the 6,969 matches.
- Dropped points: the importer finds 15 matched places with an OpenStreetMap point, not 19. Four of them are disputed. They have no stored point anyway and stay `disputed`, because `unknown` would hide the dispute. Sodom is not among the 15: its point lies in a shape drawn by OpenBible.info, not in one from OpenStreetMap.
- Rule version 2 (0048.6) gives the same matches. It changes only which modern name is stored, see "Modern name" in [05](05-data-model-and-api.md).
- Rule version 3: key exception, confirmed by the maintainer. STEP's `Moab@Gen.19.37b` is joined like the dataset's `Moab@Gen.36.35` ("Moab 1"), which neither id nor name did. The verse and name rules still apply: 148 of 160 pairs match. The table above is rule version 1; version 3 gives 7,117 matches, 1,018 places, 619 of them secure.
