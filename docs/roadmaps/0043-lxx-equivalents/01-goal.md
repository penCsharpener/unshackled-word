# 0043 · Goal

## Missing today

The app has the Hebrew text, the Septuagint (Swete, roadmap [0028](../0028-lxx-rahlfs/index.md)) and a table for links between them, `LxxHebrewLinks`. That table is almost empty: the dev database holds **30** links, all in verses confirmed by hand, for 486,313 LXX words. So a reader who opens a Hebrew word cannot see how the Septuagint renders it, and hovering a Greek word marks nothing outside those verses.

MACULA Hebrew, which SeedDb already downloads for "Satzbau" (roadmap [0033](../0033-syntax-relations/index.md)), carries a Greek equivalent and its Strong's number for most Hebrew morphemes. We drop both columns while parsing.

## End state

- The word detail of an Old Testament word shows its Greek equivalent in Swete's spelling: "Anfang" in Gen 1:1 shows ΕΝ ΑΡΧΗ (Swete prints book openings in capitals).
- In the LXX panel, hovering a Greek word marks the Hebrew word and its German rendering, and an opened German word marks its Greek one.
- The Strong's page of a Hebrew word lists its Greek equivalents with counts, and a Greek word lists the Hebrew words it stands for.
- The LXX review page shows where MACULA and our own links disagree.
- Only certain results are shown. Where the match is not clear, the app shows nothing.

This covers the README item "Hebrew OT tagged with the Greek LXX OT", from a third-party source and not as data of our own.

## Out of scope

- **Semantic frames** (column `frame`): a later roadmap.
- Louw-Nida and SDBH data (`lexdomain`, `contextualdomain`, `coredomain`, `sdbh`, `sensenumber`): not imported; upstream uses SDBH by permission only.
- Copying MACULA links into `LxxHebrewLinks`, the seed files or AI prompts.
- Lemma and parse of LXX words. They stay with the tags of 0028.
- Editing the MACULA equivalents, and AI runs that fill their gaps.
- Cutting LXX verses in the book view at linked words instead of by share (roadmap [0042](../0042-book-view-original-text/02-decisions.md)). The links make it possible; it needs its own check.
- MCP tools and grammar search.
