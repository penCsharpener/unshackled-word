# 0035 · Note

## The idea

AI runs cost real money. Their results must not get lost when they are still proposals, and a fresh installation
should receive them from the repo seed. Maintainer decision (2026-12-07, during roadmap 0034): **apply to all AI
content that can be confirmed and exported as seed** what roadmap 0034 does for word composition.

## The rule (as built in 0034, `04-seed.md` there)

- The seed carries a `Status` column per row: `confirmed` or `proposed`. Old files without it import as `confirmed`.
- Export writes both kinds, in a deterministic order so diffs stay small. Still no ids, user ids, run ids, notes or
  dates, and no STEP or other third-party text.
- Import never lets a proposal replace or touch a confirmed set. A proposal is inserted only where nothing local
  exists for that key; a local proposal is kept; an imported confirmed set discards a local proposal for the key.
- The report counts proposals inserted and kept next to the existing counters.
- Source priority (human > confirmed AI > vocab > text-parse) is applied on import, not only on writing.

## Candidates (to verify when the roadmap is evaluated)

These exist today and keep AI proposals out of their seed, or have no seed at all. Each needs a look at its own
tables, review flow and seed format first:

- LXX tags and Hebrew links (roadmap 0028): `LxxWordTags` / `LxxHebrewLinks` have `proposed` and `confirmed`;
  the seed code says proposals never leave the database.
- Agent mappings of Elb1871 / revision verses (roadmaps 0016, 0018): the AI proposals before a maintainer
  confirms them; the mapping and revision seeds are confirmed-only.
- Vocab: AI-generated forms, meanings and roots (roadmaps 0022, 0030): vocab and root seed.
- TSK curation proposals (roadmap 0024): `TskCurationProposals`.
- MCP `submit_mapping_proposal` (roadmap 0016): maintainer-confirmed proposals from outside.

## Open questions

- One shared mechanism (a common seed envelope with `Status`, shared import rules and report counters) or each seed
  adopting the rule on its own?
- Do proposals of different runs for the same key need a rule (keep the newest, the best, all)? Roadmap 0034 keeps
  one proposal set per key and does not store a run in the seed.
- Seed size: proposals can be many more rows than confirmed ones. Is one file per kind still readable in git?
- Should a seed carry a "cost already spent" hint (model, run size) so nobody repeats the run?
