# 0039 · Decisions

## Confirmed by the maintainer (2026-12-21)

- **The draft** ([claude.ai](https://claude.ai/artifact/G5s7D9H8KZJJtbVTi1xayL)) is the reference for look and behaviour.
- **Second column** as soon as there is room for twice the German column. It goes on the left. A **third column** goes on the right.
- **Left:** Grundtext, LXX, Satzbau. **Right:** Verweise (TSK), Ähnlich. With two columns the left one offers all five.
- **Word details always open in the fly-out.** With three columns it covers the right column. With two columns it covers the **left** one, for now: the text must not move. This has to stay easy to change ([03](03-layout.md)).
- **Phone:** original text, cross references and the other tools can be shown under every verse if the reader wants it.
- **Picker:** books fill a column from top to bottom before the next one starts, and choosing a book never moves the others.

## Assumptions, to confirm before the row starts

| Assumption | Row |
|---|---|
| Two columns start at 80rem (1280 px), three at 120rem (1920 px). (Changed in 0.24.11: with two columns both are equally wide.) The German column is at most 65ch and uses `text-xl` instead of `text-2xl` while there are two columns | 0039.2f |
| **The verse number keeps its meaning from roadmap 0038:** with tracking on it ticks the verse. A verse becomes active through a word of it or its new "Vers wählen" action. Without tracking, the number selects the verse too | 0039.3f |
| `←` and `→` step through words while a word is selected, otherwise they change the chapter as today | 0039.1f |
| The verse icons appear on the active and the hovered verse only. Their space stays reserved, so nothing moves | 0039.3f |
| Chapter note, reading switch and "KI neu" move into a "⋯" menu beside the chapter heading | 0039.5f |
| The version menu shows only the names the API returns. The explanations in the draft were invented and are not used | 0039.5f |
| Psalms are listed 1–150 without the five books of today's picker, as in the draft | 0039.4f |

## Findings in the code

- **Verse numbers are taken.** The draft selects a verse by its number, but `ReadingVerseNumber` (0038) ticks it, drags ranges and extends with Shift.
- **No request is missing.** Chapter-level hooks for all five tools exist in `lib/bible/sidePanel.ts`. The texts of the cross references come per verse from `crossReferenceTexts`. For Philippians 4:8 that is 73 references and 84 KB, so it is loaded for the active verse only.
- **The fly-out has nowhere to go before the columns exist.** Hover card and pinned card live in the right margin from 64rem (`MarginStack`). With two columns that margin is gone, so the fly-out comes first (0039.1f).
- **The page scrolls the window, the draft scrolls a pane.** Verse links, the syntax jump, reading marks and the sticky offsets all depend on the window. The window stays the scroller; side columns are sticky ([03](03-layout.md)).
- **Only one tool can be shown at a time today** (`uw.sidePanel`), and `g` cycles through them. The new state needs one value per side plus a set for the phone.
- **`ReaderWide` measures the free width** of `<main>` for the mapping editor and must cover the side columns.
- `ChapterPage.tsx` has 1,626 lines and 13 test files with 4,091 lines. Many tests look for today's cards, icon row and slider.
