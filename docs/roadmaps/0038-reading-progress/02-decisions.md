# 0038 · Decisions

## Confirmed by the maintainer (2026-12-21)

- **Draft 6 of the [click dummy](../../drafts/reading-progress.html):** tickable verse numbers, "Bis hier gelesen" at the verse end, optional floating button with action ring; the verse ring opens from the action ring.
- **Named read-throughs** instead of one permanent tick per verse.
- **Login only.** Anonymous readers see the reader exactly as today.

## Plan decisions, approved 2026-12-21

| Assumption | Row |
|---|---|
| A read-through always covers the whole Bible; the overview also shows progress per book | 0038.1 |
| The first tick creates the first read-through ("Durchgang 1"), so there is no setup step | 0038.1 |
| Exactly one read-through is active; the reader marks only in that one | 0038.1 |
| Tracking is on for signed-in readers and can be switched off per device | 0038.1f |
| Reaching 100 % suggests finishing the read-through but never does it alone | 0038.4f |
| The floating button is off by default; its position (left, centre, right) is a setting per device | 0038.5f |

## Findings in the code

- **The structure endpoint has the wrong totals for this.** `meta-bible/structure` returns `VersesPerChapterHeb`. In 133 chapters that differs from the stored Elb1871 verses (Genesis 31: 55 against 54), and it lists a Malachi 4 that Elb1871 does not have. Totals must come from `Elb1871Verses`.
- **One verse has text but no words:** Revelation 22:21 is in `Elb1871Verses` and missing in `Elb1871Words`, and the reader builds verses from words. Without a fix, Revelation 22 can never be completed by ticking verses.
- **The left margin is taken.** `ChapterPage.tsx` draws the bar of revised verses at `-left-3` and the bracket of notes at `-left-6`. The read line therefore goes inside the new number column.
- **The number is an inline `<sup>`.** It is too small to tap, so it moves into its own column, only while tracking is on.
- **`ChapterPage.tsx` has 1574 lines and renders verses inline,** without `memo`. Read state must not live there (project rule on render slices).
- **The bottom edge is shared:** the word info footer (`fixed bottom-0 z-30`, below md) and the toast stack (`z-50`).
- **`Toast` has no action button.** Undo needs one.
- **Left and right arrow keys change the chapter,** unless the event is `defaultPrevented`. Rings and grids must prevent the default.
