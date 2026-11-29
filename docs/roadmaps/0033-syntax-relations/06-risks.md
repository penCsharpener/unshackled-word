# 0033 · Risks worth naming before starting

- **MACULA's interpretation is shown as fact, and we cannot correct it.** "αὐτοῦ refers to λόγος" is an
  exegetical claim; where MACULA is wrong or debatable (John 1:3–4 punctuation, constructio ad sensum), readers see
  only its reading. Mitigation: the panel names MACULA as the source on every view, and mistakes are reported
  upstream. If corrections pile up, that is the signal to add our own override layer (the dropped editing plan).
- **The head is our derivation, not MACULA's data.** MACULA ships phrase trees; the word → word head and the label
  come from our rules (elided verbs, coordination, apposition). A wrong rule mislabels thousands of words at once
  without anyone noticing. Mitigation: unit tests on hand-checked verses in 0033.4, and spot checks of one Gospel
  chapter and one psalm in the dummy and after import before 0033.5f ships.
- **Text and edition mismatch.** Nestle 1904 and WLC are not exactly STEP's text: about 4 % of STEP Greek words
  (TR/Byz-only) and up to 6 % in Lamentations have no counterpart, and a link can point at a MACULA word we
  don't show. The reader marks those words and falls back to a text-only chip; nothing is guessed.
- **Big download, long import.** About 1 GB in total (721 MB of Hebrew chapter files). Optional catalog entry, cached in
  `temp/`, streaming parser; the import must not hold all trees in memory.
- **Pinned commits age.** Clear-Bible keeps fixing data. A newer commit changes ids rarely but changes trees;
  because the tables are caches, an update is a setting change plus re-import. Check the alignment report after
  each bump.
- **No LXX.** The reader's "Satzbau" mode is missing for the LXX, while the LXX side panel exists. That
  difference is deliberate and documented in [01-goal.md](01-goal.md#out-of-scope).
