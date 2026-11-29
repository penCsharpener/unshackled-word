# 0033 · Goal

## What is missing

The app knows what each original word *is* (lemma, Strong's, morphology) and how it is translated (mapping), but not
what it *belongs to*. A reader cannot see that in Rev 1:1 ὁ belongs to θεός, that αὐτοῦ in John 1:3 refers back to
the λόγος of 1:1, that a participle describes a particular noun, or which verb an adverb modifies.

MACULA Greek (Nestle 1904) and MACULA Hebrew (WLC) hold exactly this: syntax trees, pronoun referents and implied
subjects for the whole NT and OT. The 0033.1 check ([index.md](index.md#status-2026-11-29)) showed that 98.9 % of
their words line up with our STEP words and about 96 % of their referents are usable.

## End state

- MACULA is downloaded on the fly (pinned commits) and imported into raw tables, like STEP. It is never
  redistributed, never edited, and is not part of the seed or the backup.
- On import, every MACULA token gets its **head** (derived from the tree) with a readable relation label, and the
  STEP word it lines up with.
- A new read-only side panel mode **"Satzbau"** in the reader (NT and OT) shows per verse which word belongs to
  which, plus pronoun referents and implied subjects, even when they sit in another verse or book. Hovering a word
  highlights its head, its dependents and its referent in the panel and in the German text (through the existing
  mappings).
- MACULA is credited in the panel and on the About page as CC BY 4.0 requires.

## Out of scope

- Editing, AI runs, a review flow and im-/export of our own syntax data (decided 2026-11-29: MACULA only).
- The LXX: MACULA has no Septuagint. Signal to revisit: Clear-Bible publishes an LXX dataset, or LXX syntax
  becomes a priority (then an AI/editing plan for that one corpus is needed).
- About 4 % of STEP Greek words that only exist in TR/Byzantine editions; they show no links.
- Relations between German words, public API beyond the reader endpoint, MCP, grammar search over relations.
