# 0039 · Components and settings

## New (approve before the row that adds them)

| Component | Purpose | Row |
|---|---|---|
| `WordDetail` | Content of the word detail, knows no position ([04](04-word-detail.md)) | 0039.1f |
| `WordFlyout` | Shell of the fly-out, placed by `data-flyout` | 0039.1f |
| `StudySheet` | Non-modal bottom sheet with the heights peek and expanded | 0039.1f |
| `ReaderColumns` | Grid of the reader with optional side columns, heads and tabs (uses `Tabs`) | 0039.2f |
| `VerseStudyPane` | Verweise or Ähnlich of the active verse; used by both columns and the sheet | 0039.3f |
| `BookChapterPicker` | Picker with fixed areas ([05](05-header-and-picker.md)) | 0039.4f |
| `ChapterEndNav` | The two named links after the last verse | 0039.5f |
| `StudyDock` | Bottom bar on the phone | 0039.6f |

No new dependency.

## Changed

`HeaderMenu` gets entries that run an action instead of linking, for the version and the "⋯" menu. `VerseSide` gets compact references. `VerseActions` gets "Vers wählen" and is shown on the active and the hovered verse only. `ReaderWide`, `ReadingFab` and `Toast` get new offsets.

## Removed

`WordDetailPopover`, `HeaderWordInfo` with `WordInfoCard`, `lib/headerInfo`, `MarginStack`, `HeaderPickerBar`, `SidePanelModeToolbar`, `SidePanelRail` (became `StudyToolOptions`, the content of the tool heads), `LevelSlider`, `BibleChapterPicker`, `ChapterNavLink`. A component goes in the row that replaces its last use; 0039.8f checks for leftovers.

## Settings in localStorage

| Key | Value | Taken over from |
|---|---|---|
| `uw.reader.left` | tool of the left column | `uw.sidePanel` if it is one of the five tools, otherwise `original` |
| `uw.reader.right` | `tsk` or `similar` | `uw.sidePanel` if it is one of the two, otherwise `tsk` |
| `uw.reader.columns` | which side columns are hidden | left hidden if `uw.sidePanel` is `off` |
| `uw.reader.inline` | set of tools under each verse | `uw.sidePanel` if it is not `off` |

A stored tool the chapter does not have (LXX in the New Testament) falls back to Grundtext without overwriting the setting, like `effectiveSidePanelMode` today. `uw.sidePanel` is read once and then left alone. `g` goes to the next tool of the left column, and on a narrow screen to the next single tool under the verses.
