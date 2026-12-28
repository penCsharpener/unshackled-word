# 0044 · Goal

## Missing today

Many readers mark their printed Bible with highlighters, underlines and brackets. The app has only fixed colours: speakers (roadmap [0041](../0041-speaker-colors/index.md)), search hits and the marks of an opened word. Nobody can mark a theme, or give a word its own mark throughout the Bible.

The model is a printed Bible marked by hand (photos of the maintainer): highlighter backgrounds that run on over line breaks, underlines on top of a background, blue square brackets around a phrase over several lines.

## End state

- **An editor** in which users define their own colour codes, and **a view** in the reader that shows them. The app ships no colour code, only the tools to make one.
- A **colour layer** is such a code: styles, rules and tags under one name. Any reader can switch on one layer; its creator edits it.
- A **style** of a layer has a meaning, written by its creator, and a look: one mark or a combination of background, brackets, quotation marks, underline, dotted underline, box, circle, margin line, bold and italic.
- There are **two ways to tag, in one system**:
  1. **In the reader**, occurrence by occurrence, by selecting German words.
  2. **By Strong's number**, a rule for all occurrences. A rule can also name a word class (names of persons, places or peoples, cardinals, ordinals). The editor shows what a rule hits and lets single occurrences be left out.
- The editor must be able to express, for example: proper names with a grey background, "Engel" with a dark green underline, numerals with a yellow background. These are examples, not content of the app.
- Tags belong to the Greek or Hebrew words. They show in the German text at every literalness level, in the original text and in the Septuagint, as far as words are linked.
- Colours exist only on a light page. While a layer is on, every surface that shows tags is light, side panels included; the rest of the app keeps its theme.
- Speaker colours and colour layers are separate views: one or the other.
- It works in "Fließtext" and "Buch", there also with Grundtext or LXX on the pages. No line of the book view moves.
- A maintainer picks the layers that go into the seed.

## Out of scope

- Several layers at once, and suggesting changes to somebody else's layer.
- **Ready-made colour codes**, preset styles or rules, and suggestions which word gets which colour.
- Private layers.
- **Deferred to a later iteration:** copying a layer, also an imported one, and editing the copy.
- AI runs that tag.
- Colour tags on other pages: search results, Strong's occurrences, notes, "Satzbau", vocabulary, MCP.
- Coloured text, freely chosen colours, dark variants of the colours.
- Handwritten notes in the margin (notes exist, roadmap 0023), printing and image export.
- Tags on Septuagint words without a Hebrew counterpart.
