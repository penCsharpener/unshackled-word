# 0033 · Decisions

## Maintainer decisions (2026-11-29)

| Topic | Decision |
|---|---|
| Roadmap 0004 | Superseded by this roadmap; STEP `ConjoinWord` is no longer needed because MACULA covers it |
| Source | **MACULA only**: Greek Nestle 1904, Hebrew WLC. No editing, no AI, no export of our own syntax data |
| Corpora | Greek NT and Hebrew OT. The LXX is left out because MACULA has none |
| Text layer | Links come from original words and show on the STEP words they line up with; German highlighting goes through the existing mappings |
| Distance | Referents may point anywhere (other verse, chapter, book); the reader shows them as chips |

## Consequences

- **The tables are rebuildable caches.** They hold only downloaded data plus values computed from it (head,
  label, STEP word), so a re-import may truncate and reload them at any time. There is no user data to protect.
- **Licence:** CC BY 4.0, © Biblica. Attribution required in the app: "MACULA Greek Linguistic Datasets" /
  "MACULA Hebrew Linguistic Datasets" with the GitHub links. The licence does not cover the SBLGNT text or the
  MARBLE word-sense columns (`domain`, `ln`), so neither is imported. Nestle 1904 is public domain.
- **Labels:** MACULA's own labels, shown in German/English through i18n: clause roles (`s` Subjekt, `o` Objekt,
  `io` indirektes Objekt, `o2` zweites Objekt, `p` Prädikativ, `adv` Adverbiale, `v` Prädikat, `vc` Kopula) and
  phrase rules reduced to a few relations (Artikel, Attribut, Apposition, Genitivattribut, Präposition, Konjunktion).
  No mapping to Universal Dependencies.
- **Not part of Ersteinrichtung by default:** the MACULA import is its own `SeedCatalog` entry (download about
  90 MB Greek + 721 MB Hebrew trees and 104 MB TSV), so a self-hoster can skip it.
- Version: the roadmap starts at **0.18.0**; migration **`0061_Macula.sql`**.

## Code findings the plan rests on

- Side panel modes: `SidePanelMode = "tsk" | "original" | "lxx" | "similar" | "off"` in
  `src/UnshackledWord.Web/src/lib/bible/sidePanel.ts`; "Satzbau" becomes `"syntax"`.
- STEP Hebrew `LxxRefId` uses English versification; Hebrew versification is in `AltChapter`/`AltVerse` when it
  differs. MACULA Hebrew uses Hebrew versification, so alignment keys use the Alt values.
- MACULA Hebrew rows are morphemes (475,911); `ref` `GEN 1:1!2` groups them into words (305,517). Referent ids in
  `participantref`/`subjref` drop the `o` prefix of `xml:id`.
- STEP word ids are `SERIAL`. The alignment column is recomputed after any STEP re-import.
