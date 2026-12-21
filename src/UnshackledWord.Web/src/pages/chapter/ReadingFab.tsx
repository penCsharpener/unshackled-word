import { memo, useCallback, useRef, useState, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams } from "react-router";
import { Button } from "@/components/Button";
import { RadialMenu, type RadialMenuHandle } from "@/components/RadialMenu";
import { VerseRing } from "@/components/VerseRing";
import { scrollToId } from "@/lib/quality/scroll";
import type { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { readingOverviewPath } from "@/lib/reading/paths";
import type { ReadingFabPosition } from "@/lib/reading/settings";
import { PAINT_HANDLE } from "@/lib/reading/useRangePaint";
import { useHold } from "@/lib/useHold";
import { DOUBLE_CHECK_ICON, type ReadingAction, readingActions } from "./readingActions";

export interface ReadingFabProps {
  store: ChapterReadingStore;
  /** verse numbers the reader shows */
  verses: readonly number[];
  /** how many of them are read */
  read: number;
  position: Exclude<ReadingFabPosition, "off">;
  /** next chapter, opened by a tap once this one is read; without it the tap does nothing then */
  nextPath?: string;
  /** e.g. "Johannes 4" */
  nextLabel?: string;
}

/** A resume point below this share of the viewport is scrolled up after a tap. */
const COMFORT_SHARE = 0.7;

interface RingRequest {
  store: ChapterReadingStore;
  /** entries of the action ring; undefined = the verse ring is open */
  actions?: ReadingAction[];
  keyboard: boolean;
}

const rowOf = (verse: number) => document.getElementById(`v${verse}`);

/** Lower edge of what the reader can see: the word info footer covers the bottom on small screens. */
function visibleBottom(): number {
  const footer = document.documentElement.style.getPropertyValue("--word-info-h");
  return window.innerHeight - (Number.parseFloat(footer) || 0);
}

/** Last verse whose text ends inside the visible part (a panel below the text does not count). */
function lastVisibleVerse(verses: readonly number[]): number {
  const bottom = visibleBottom();
  const isVisible = (verse: number) => {
    const row = rowOf(verse);
    const text = row?.querySelector(".verse-main") ?? row;
    return text !== null && text.getBoundingClientRect().bottom <= bottom + 1;
  };
  return verses.findLast(isVisible) ?? verses[0] ?? 1;
}

function goTo(verse: number) {
  scrollToId(`v${verse}`);
  rowOf(verse)?.querySelector<HTMLElement>(`[${PAINT_HANDLE}]`)?.focus({ preventScroll: true });
}

function isComfortablyVisible(verse: number): boolean {
  const row = rowOf(verse);
  if (!row) return true;
  const { top, bottom } = row.getBoundingClientRect();
  const hiddenByHeader = Number.parseFloat(getComputedStyle(row).scrollMarginTop) || 0;
  return top >= hiddenByHeader - 1 && bottom <= visibleBottom() * COMFORT_SHARE;
}

/**
 * Floating button of the reader (roadmap 0038.5f): a tap marks the resume point, whose number it shows, or opens the
 * next chapter once this one is read. Hold, right click or arrow up opens the action ring, which leads to the verse
 * ring. Open ring and hold are local
 * state, so the page does not re-render.
 */
export const ReadingFab = memo(function ReadingFab({
  store,
  verses,
  read,
  position,
  nextPath,
  nextLabel,
}: ReadingFabProps) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { bookId, chapter } = useParams();
  const button = useRef<HTMLButtonElement>(null);
  const ring = useRef<RadialMenuHandle>(null);
  const [request, setRequest] = useState<RingRequest>();
  // another chapter (browser back): the actions of the old one must not stay on screen
  const open = request?.store === store ? request : undefined;
  const resume = useSyncExternalStore(store.subscribe, store.resumePoint);

  const { holding, handlers } = useHold({
    onTap: () => {
      const verse = store.resumePoint();
      if (verse === undefined) {
        if (nextPath) navigate(nextPath);
        return;
      }
      store.mark([verse], true);
      const following = store.resumePoint();
      if (following !== undefined && !isComfortablyVisible(following)) scrollToId(`v${following}`);
    },
    onHold: (keyboard) =>
      setRequest({
        store,
        actions: readingActions({
          store,
          verses,
          visible: lastVisibleVerse(verses),
          goTo,
          openVerseRing: () => setRequest({ store, keyboard }),
          openOverview: () =>
            navigate(readingOverviewPath({ bookId: Number(bookId), chapter: Number(chapter) })),
          t,
        }),
        keyboard,
      }),
    onSlide: (point) => ring.current?.slide(point),
    onRelease: () => ring.current?.release(),
    onCancel: () => ring.current?.cancel(),
  });
  const preview = useCallback(
    (action: ReadingAction | undefined) => store.highlight(action?.preview ?? []),
    [store],
  );
  const close = useCallback(() => setRequest(undefined), []);

  const progress = t("reading.chapterProgress", { read, total: verses.length });
  const share = verses.length > 0 ? (read / verses.length) * 100 : 0;
  const label =
    resume !== undefined
      ? t("reading.fab.mark", { verse: resume })
      : nextPath
        ? t("reading.fab.doneNext", { reference: nextLabel })
        : t("reading.chapterDone");
  return (
    <>
      <Button
        ref={button}
        variant="inline"
        className="reading-fab"
        data-position={position}
        data-holding={holding || undefined}
        data-open={open ? true : undefined}
        aria-label={label}
        aria-haspopup="menu"
        aria-expanded={open !== undefined}
        title={t("reading.fab.hint")}
        {...handlers}
      >
        <svg
          aria-hidden="true"
          viewBox="0 0 64 64"
          className="absolute inset-0 size-full -rotate-90"
          fill="none"
          strokeWidth="5"
        >
          <circle cx="32" cy="32" r="28" className="stroke-chart-empty" />
          <circle
            cx="32"
            cy="32"
            r="28"
            pathLength="100"
            strokeDasharray={`${share} 100`}
            className="stroke-read"
          />
          <circle cx="32" cy="32" r="28" pathLength="100" className="reading-fab-hold" />
        </svg>
        <span aria-hidden="true" className="relative grid place-items-center leading-tight">
          {resume !== undefined ? (
            <>
              <span className="text-xs text-fg-muted">{t("reading.fab.verse")}</span>
              <span className="font-semibold tabular-nums">{resume}</span>
            </>
          ) : (
            <>
              {nextPath && <span className="text-xs text-fg-muted">{t("reading.fab.next")}</span>}
              <svg
                aria-hidden="true"
                viewBox="0 0 24 24"
                className="size-5"
                fill="none"
                stroke="currentColor"
                strokeWidth="2"
                strokeLinecap="round"
                strokeLinejoin="round"
              >
                <path d={nextPath ? "M4 12h15M13 6l6 6-6 6" : DOUBLE_CHECK_ICON} />
              </svg>
            </>
          )}
        </span>
      </Button>
      {open && !open.actions && (
        <VerseRing
          store={store}
          verses={verses}
          anchor={button}
          autoFocusVerse={open.keyboard}
          onClose={close}
        />
      )}
      {open?.actions && (
        <RadialMenu
          ref={ring}
          label={`${t("reading.tracking")}: ${progress}`}
          items={open.actions}
          anchor={button}
          centre={{ value: `${read} / ${verses.length}`, text: t("reading.ring.versesRead") }}
          closeLabel={t("reading.ring.close")}
          autoFocusItem={open.keyboard}
          onActiveChange={preview}
          onClose={close}
        />
      )}
    </>
  );
});
