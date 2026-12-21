import type { TFunction } from "i18next";
import type { RadialMenuItem } from "@/components/RadialMenu";
import type { ChapterReadingStore } from "@/lib/reading/chapterStore";

/** An entry of the action ring; `preview` are the verses it would mark, tinted while it is hovered or focused. */
export interface ReadingAction extends RadialMenuItem {
  preview?: readonly number[];
}

export interface ReadingActionContext {
  store: ChapterReadingStore;
  /** verse numbers the reader shows */
  verses: readonly number[];
  /** last fully visible verse */
  visible: number;
  goTo: (verse: number) => void;
  /** opens the ring with one segment per verse */
  openVerseRing: () => void;
  /** opens the overview page `/reading` at this chapter */
  openOverview: () => void;
  t: TFunction;
}

const VERSE_RING_ICON =
  "M3 12a9 9 0 1 0 18 0a9 9 0 1 0-18 0M8 12a4 4 0 1 0 8 0a4 4 0 1 0-8 0M12 3v5M12 16v5M3 12h5M16 12h5";
const OVERVIEW_ICON = "M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z";
export const DOUBLE_CHECK_ICON = "M2 12.5 6.5 17 15 7M11 16l1 1 9.5-10";

/** Entries of the action ring, clockwise from the top (3 to 8). A new action is one more entry here. */
export function readingActions({
  store,
  verses,
  visible,
  goTo,
  openVerseRing,
  openOverview,
  t,
}: ReadingActionContext): ReadingAction[] {
  const run = store.runTo(visible);
  const first = run[0];
  const unread = verses.filter((verse) => !store.isRead(verse));
  const complete = unread.length === 0;
  const resume = store.resumePoint();
  const change = store.lastChange();
  return [
    {
      key: "upTo",
      label: t("reading.ring.upTo", { verse: visible }),
      description:
        first === undefined
          ? t("reading.ring.alreadyRead", { verse: visible })
          : first === visible
            ? t("reading.ring.markOne", { verse: visible })
            : t("reading.ring.markRange", { first, last: visible }),
      icon: "M12 3v11M7.5 10l4.5 4.5 4.5-4.5M4 20h16",
      disabled: first === undefined,
      preview: run,
      onSelect: () => store.mark(run, true),
    },
    {
      key: "chapter",
      label: t("reading.ring.chapter"),
      description: t(complete ? "reading.ring.unmarkChapter" : "reading.ring.markChapter"),
      icon: DOUBLE_CHECK_ICON,
      preview: unread,
      onSelect: () => store.mark(verses, !complete),
    },
    {
      key: "verses",
      label: t("reading.ring.verses"),
      description: t("reading.ring.versesHint"),
      icon: VERSE_RING_ICON,
      disabled: verses.length === 0,
      onSelect: openVerseRing,
    },
    {
      key: "overview",
      label: t("reading.ring.overview"),
      description: t("reading.ring.overviewHint"),
      icon: OVERVIEW_ICON,
      onSelect: openOverview,
    },
    {
      key: "resume",
      label: t("reading.ring.resume"),
      description:
        resume === undefined
          ? t("reading.chapterDone")
          : t("reading.ring.goToVerse", { verse: resume }),
      icon: "M6 3h12v18l-6-5-6 5Z",
      disabled: resume === undefined,
      onSelect: () => resume !== undefined && goTo(resume),
    },
    {
      key: "undo",
      label: t("reading.ring.undo"),
      description: t(change ? "reading.ring.undoLast" : "reading.ring.nothingToUndo"),
      icon: "M9 3 4 8l5 5M4 8h10a6 6 0 0 1 0 12h-3",
      disabled: change === undefined,
      onSelect: () => change && store.undo(change),
    },
  ];
}
