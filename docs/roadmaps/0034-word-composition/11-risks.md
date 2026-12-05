# 0034 · Risks worth naming before starting

- **Licence of the Open Scriptures files (CC-BY-SA).** The JSON says "Copyright Open Scriptures, CC-BY-SA, derived
  from XML"; the Strong's texts of 1890/1894 are public domain. We treat it like STEP: downloaded at seed time,
  never in the repo, never served as text, the seed holds only keys and kinds (facts), and the About page names
  Open Scriptures. Open question: whether share-alike could be read as reaching derived facts; if the maintainer
  wants certainty, ask Open Scriptures or parse the public-domain XML instead.
- **Text-parse rows are confirmed without review** (decision 4). A wrong rule writes hundreds of wrong links at
  once. Mitigation: golden pairs, the dry-run diff before a builder change, the text-parse spot check in 0034.15,
  and re-runs replace only `text-parse` rows, so a fix is cheap.
- **Strong's numbering ≠ STEP numbering.** STEP splits numbers with `Extra` letters (`H1004A`, `G2384G`); a plain
  Strong's number can hit the wrong variant. The mapping rule writes only unique matches and spreads a parent's
  derivation only over variants with the same spelling; the rest is ambiguous and goes to the AI.
- **Ambiguous homographs.** 31 Abbott-Smith derivations and an unknown number of Strong's components match
  several entries. Nothing is written for them; the report lists them.
- **Keys without FKs.** Nothing stops a key that does not exist (typo, STEP drops a number). The CHECK enforces
  the format, data quality lists unknown keys, and the validator checks every AI or human key against the lexicon.
- **The generated key column on a STEP table.** An importer that inserts without a column list would fail. 0034.2
  checks every STEP importer; the measure in 0034.1 decides keys vs the id fallback.
- **Wrong AI proposals reach the public page.** AI rows are `proposed`, keys and forms are validated, `low` is
  flagged, bulk confirm needs a spot check, confirmed AI rows keep the KI badge.
- **Write-back changes vocab roots.** Only missing roots are added and only `human` sets replace a differing
  non-manual root; `manual` roots are never touched; preview first. Composition and vocab cannot ping-pong: a
  `vocab`-sourced set is never written back.
- **Cost.** After both text sources many Hebrew/Aramaic and some Greek entries remain (measured in 0034.7).
  Estimate before start, `MaxCostUsd` per run, priority order, cached prefix, proper names left out.
- **Hebrew.** The Strong's dictionary gives Hebrew a text source now, but "from an unused root" and weak roots stay
  judgement calls. `unknown` is an allowed answer, and the Hebrew spot check is separate.
- **Aramaic.** 669 entries; links to Hebrew roots are allowed (decision 2), loan words from Persian or Akkadian
  become `foreign` rather than a forced Hebrew link.
- **Half-done states.** Every writer writes links and the check row in one transaction; a run stopped by the cost
  limit leaves the rest unchecked, which is a valid state.
