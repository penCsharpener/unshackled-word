import {
  type KeyboardEvent,
  memo,
  type PointerEvent,
  type RefObject,
  useCallback,
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  useSyncExternalStore,
} from "react";
import { useTranslation } from "react-i18next";
import {
  clamp,
  followAngle,
  type Point,
  polarAt,
  ringPoint,
  ringSegment,
  segmentAt,
  VERSE_RING,
} from "@/lib/radial";
import type { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { CLICK_SUPPRESS_MS } from "@/lib/reading/useRangePaint";
import { useRing } from "@/lib/useRing";
import { Button } from "./Button";

export const VERSES_PER_PAGE = 40;

export interface VerseRingProps {
  store: ChapterReadingStore;
  /** verse numbers the reader shows, ascending; not always 1..n */
  verses: readonly number[];
  /** the opening button: the ring opens around it, and it gets the focus back */
  anchor: RefObject<HTMLElement | null>;
  /** opened by keyboard: starts on the resume point */
  autoFocusVerse?: boolean;
  onClose: () => void;
}

interface Range {
  from: number;
  to: number;
}

interface Drag {
  pointer: number;
  from: number;
  to: number;
  read: boolean;
  /** followed angle; undefined while the pointer is near the centre, where the angle means nothing */
  angle: number | undefined;
}

const STEPS: Record<string, number> = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 };
const SEGMENT = "data-ring-verse";
/** Closer to the centre than this (viewBox units) a drag does not follow the pointer. */
const DEAD_ZONE = VERSE_RING.inner / 2;
const LABEL_RADIUS = VERSE_RING.inner - 9;
const LABEL_STEP = 5;

/**
 * Donut with one segment per verse, 40 per page (roadmap 0038.6f). Tap toggles a verse, a drag round the ring marks a
 * range with one request: the first verse decides whether it marks or unmarks. A drag stops at the top, between the
 * last and the first segment, instead of jumping across. Each segment re-renders only for its own verse.
 */
export const VerseRing = memo(function VerseRing({
  store,
  verses,
  anchor,
  autoFocusVerse = false,
  onClose,
}: VerseRingProps) {
  const { t } = useTranslation();
  const { overlay, ring, place, close } = useRing(anchor, VERSE_RING, onClose);
  const [chosenPage, setPage] = useState(() => {
    const resume = store.resumePoint();
    return resume === undefined
      ? 0
      : Math.max(0, Math.floor(verses.indexOf(resume) / VERSES_PER_PAGE));
  });
  const pages = Math.max(1, Math.ceil(verses.length / VERSES_PER_PAGE));
  const page = Math.min(chosenPage, pages - 1);
  const shown = verses.slice(page * VERSES_PER_PAGE, (page + 1) * VERSES_PER_PAGE);
  /** verses under the pointer, in the drag or focused */
  const [active, setActive] = useState<Range>();
  const drag = useRef<Drag>(undefined);
  const handledAt = useRef(Number.NEGATIVE_INFINITY);
  /** verse the arrow keys start from */
  const cursor = useRef<number>(undefined);
  const focusAfterPaging = useRef<number>(undefined);

  const show = useCallback(
    (range: Range | undefined) =>
      setActive((old) => (old?.from === range?.from && old?.to === range?.to ? old : range)),
    [],
  );
  const focusVerse = useCallback(
    (verse: number | undefined) =>
      ring.current
        ?.querySelector<SVGGElement>(`[${SEGMENT}="${verse}"]`)
        ?.focus({ preventScroll: true }),
    [ring],
  );
  const onVerseFocus = useCallback(
    (verse: number) => {
      cursor.current = verse;
      show({ from: verse, to: verse });
    },
    [show],
  );
  const toggle = useCallback((verse: number) => store.mark([verse], !store.isRead(verse)), [store]);
  // assistive technology: a click without a pointer gesture before it
  const onVerseClick = useCallback(
    (verse: number, detail: number) => {
      if (detail !== 0 && performance.now() - handledAt.current < CLICK_SUPPRESS_MS) return;
      toggle(verse);
    },
    [toggle],
  );

  const start = () => {
    const resume = store.resumePoint();
    return resume !== undefined && shown.includes(resume) ? resume : shown[0];
  };
  const openPage = (next: number) => {
    if (drag.current || next < 0 || next >= pages) return;
    cursor.current = undefined;
    show(undefined);
    setPage(next);
  };
  const moveTo = (index: number) => {
    const verse = verses[index];
    const target = Math.floor(index / VERSES_PER_PAGE);
    if (target === page) focusVerse(verse);
    else {
      focusAfterPaging.current = verse;
      openPage(target);
    }
  };

  // biome-ignore lint/correctness/useExhaustiveDependencies: only when the ring opens; later ticks must not move the focus
  useEffect(() => {
    if (autoFocusVerse) focusVerse(store.resumePoint() ?? verses[0]);
    else ring.current?.focus({ preventScroll: true });
  }, []);

  // biome-ignore lint/correctness/useExhaustiveDependencies: the verse can be focused once its page is rendered
  useLayoutEffect(() => {
    if (focusAfterPaging.current !== undefined) focusVerse(focusAfterPaging.current);
    // the focused verse went with its page: without a focus in the ring its keys would reach the page below
    else if (!ring.current?.contains(document.activeElement))
      ring.current?.focus({ preventScroll: true });
    focusAfterPaging.current = undefined;
  }, [page, focusVerse]);

  // closing during a drag (Escape, another chapter) takes the preview back
  useEffect(
    () => () => {
      if (drag.current) store.cancelPreview();
      drag.current = undefined;
    },
    [store],
  );

  const onPointerDown = (event: PointerEvent<HTMLElement>) => {
    if (event.button !== 0 || drag.current) return;
    if ((event.target as Element).closest("button")) return;
    const point: Point = { x: event.clientX, y: event.clientY };
    const verse = shown[segmentAt(place.current, point, shown.length, VERSE_RING) ?? -1];
    if (verse === undefined) return;
    event.currentTarget.setPointerCapture?.(event.pointerId);
    const read = !store.isRead(verse);
    const { angle } = polarAt(place.current, point, VERSE_RING);
    drag.current = { pointer: event.pointerId, from: verse, to: verse, read, angle };
    focusVerse(verse);
    show({ from: verse, to: verse });
    store.preview(verse, verse, read);
  };
  const onPointerMove = (event: PointerEvent<HTMLElement>) => {
    const point: Point = { x: event.clientX, y: event.clientY };
    const current = drag.current;
    if (!current) {
      const verse = shown[segmentAt(place.current, point, shown.length, VERSE_RING) ?? -1];
      show(verse === undefined ? undefined : { from: verse, to: verse });
      return;
    }
    if (current.pointer !== event.pointerId) return;
    const { angle, distance } = polarAt(place.current, point, VERSE_RING);
    if (distance < DEAD_ZONE) {
      current.angle = undefined;
      return;
    }
    current.angle = current.angle === undefined ? angle : followAngle(current.angle, angle);
    const index = Math.floor((current.angle * shown.length) / (2 * Math.PI));
    const verse = shown[clamp(index, 0, shown.length - 1)] as number;
    if (verse === current.to) return;
    current.to = verse;
    show({ from: Math.min(current.from, verse), to: Math.max(current.from, verse) });
    store.preview(current.from, verse, current.read);
  };
  const finish = (event: PointerEvent<HTMLElement>): Drag | undefined => {
    const current = drag.current;
    if (current?.pointer !== event.pointerId) return undefined;
    drag.current = undefined;
    handledAt.current = performance.now();
    // a finger is gone, a mouse still points at its verse
    show(
      event.pointerType === "mouse" && event.type === "pointerup"
        ? { from: current.to, to: current.to }
        : undefined,
    );
    return current;
  };
  const onPointerUp = (event: PointerEvent<HTMLElement>) => {
    const done = finish(event);
    if (!done) return;
    cursor.current = done.to;
    const from = Math.min(done.from, done.to);
    const to = Math.max(done.from, done.to);
    store.mark(
      shown.filter((verse) => verse >= from && verse <= to),
      done.read,
    );
  };

  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (event.altKey || event.ctrlKey || event.metaKey) return;
    const { key } = event;
    const onButton = (event.target as Element).closest("button") !== null;
    if (onButton && (key === "Enter" || key === " ")) return;
    if (key === "Escape") close();
    else if (key === "Tab") {
      // the ring covers the page, so the focus goes round between the verses and the buttons in the centre
      const buttons = [...(ring.current?.querySelectorAll<HTMLElement>("button") ?? [])];
      const stop = buttons.indexOf(event.target as HTMLElement) + (event.shiftKey ? -1 : 1);
      const next = stop < -1 ? buttons.at(-1) : buttons[stop];
      if (next) {
        show(undefined);
        next.focus();
      } else focusVerse(cursor.current ?? start());
    } else if (!drag.current) {
      const step = STEPS[key];
      if (step !== undefined) {
        const from = cursor.current;
        if (from === undefined) focusVerse(start());
        else moveTo((verses.indexOf(from) + step + verses.length) % verses.length);
      } else if (key === "Home") moveTo(0);
      else if (key === "End") moveTo(verses.length - 1);
      else if (key === "PageUp" && page > 0) moveTo((page - 1) * VERSES_PER_PAGE);
      else if (key === "PageDown" && page < pages - 1) moveTo((page + 1) * VERSES_PER_PAGE);
      else if (key === "Enter" || key === " ") {
        const verse = Number((event.target as Element).getAttribute(SEGMENT));
        if (verse && !event.repeat) toggle(verse);
      }
    }
    // everything else would be a shortcut of the page below, e.g. left and right for the chapter
    event.preventDefault();
  };

  return (
    // biome-ignore lint/a11y/noStaticElementInteractions: only follows the pointer; the dialog inside has roles and keys
    <div
      ref={overlay}
      className="radial-menu fixed inset-0 z-40"
      onPointerDown={onPointerDown}
      onPointerMove={onPointerMove}
      onPointerUp={onPointerUp}
      onPointerCancel={(event) => finish(event) && store.cancelPreview()}
      // the focus is set above; the browser would move it to the page
      onMouseDown={(event) => event.preventDefault()}
      onContextMenu={(event) => event.preventDefault()}
    >
      <div
        aria-hidden="true"
        data-testid="verse-ring-scrim"
        className="absolute inset-0 bg-fg/15"
        onClick={close}
      />
      <div
        ref={ring}
        role="dialog"
        aria-modal="true"
        aria-label={t("reading.verseRing.label")}
        tabIndex={-1}
        className="radial-menu-ring pointer-events-none absolute outline-none drop-shadow-lg"
        onKeyDown={onKeyDown}
      >
        <svg
          role="presentation"
          viewBox={`0 0 ${VERSE_RING.size * 2} ${VERSE_RING.size * 2}`}
          className="block size-full"
        >
          <circle
            cx={VERSE_RING.size}
            cy={VERSE_RING.size}
            r={VERSE_RING.size}
            className="pointer-events-auto fill-surface"
          />
          {shown.map((verse, index) => (
            <VerseSegment
              key={verse}
              store={store}
              verse={verse}
              index={index}
              count={shown.length}
              active={active !== undefined && verse >= active.from && verse <= active.to}
              onFocus={onVerseFocus}
              onClick={onVerseClick}
            />
          ))}
        </svg>
        <Button
          variant="inline"
          aria-label={t("reading.ring.close")}
          data-paged={pages > 1 || undefined}
          className="radial-menu-hub verse-ring-hub pointer-events-auto"
          onClick={close}
        >
          <Centre store={store} verses={verses} from={active?.from} to={active?.to} />
        </Button>
        {pages > 1 && (
          <div className="verse-ring-pages">
            <PageButton
              label={t("reading.verseRing.previous")}
              icon="M15 5l-7 7 7 7"
              disabled={page === 0}
              onClick={() => openPage(page - 1)}
            />
            <span aria-live="polite" className="text-xs text-fg-muted tabular-nums">
              {shown[0]}–{shown.at(-1)}
            </span>
            <PageButton
              label={t("reading.verseRing.next")}
              icon="M9 5l7 7-7 7"
              disabled={page === pages - 1}
              onClick={() => openPage(page + 1)}
            />
          </div>
        )}
      </div>
    </div>
  );
});

interface SegmentProps {
  store: ChapterReadingStore;
  verse: number;
  index: number;
  count: number;
  active: boolean;
  onFocus: (verse: number) => void;
  onClick: (verse: number, detail: number) => void;
}

/** Every fifth number and the first; not where it would run into the first one or its neighbour. */
const hasLabel = (verse: number, index: number, count: number) =>
  index === 0 ||
  (verse % LABEL_STEP === 0 && index > 1 && !(verse >= 100 && index === count - 1 && count > 30));

const VerseSegment = memo(function VerseSegment({
  store,
  verse,
  index,
  count,
  active,
  onFocus,
  onClick,
}: SegmentProps) {
  const { t } = useTranslation();
  const read = useSyncExternalStore(
    store.subscribe,
    useCallback(() => store.isRead(verse), [store, verse]),
  );
  const { path, middle } = ringSegment(index, count, VERSE_RING);
  const label = ringPoint(LABEL_RADIUS, middle, VERSE_RING.size);
  return (
    // biome-ignore lint/a11y/useSemanticElements: an SVG shape cannot be an input
    <g
      role="checkbox"
      tabIndex={-1}
      aria-checked={read}
      aria-label={t("reading.verse", { verse })}
      {...{ [SEGMENT]: verse }}
      className="pointer-events-auto cursor-pointer outline-none"
      onFocus={() => onFocus(verse)}
      onClick={(event) => onClick(verse, event.detail)}
    >
      <path
        d={path}
        strokeWidth="2"
        className={`${read ? "fill-read" : "fill-chart-empty"} ${active ? "stroke-fg" : "stroke-none"}`}
      />
      {hasLabel(verse, index, count) && (
        <text
          x={label.x}
          y={label.y}
          textAnchor="middle"
          dominantBaseline="central"
          className="pointer-events-none fill-fg-muted font-sans text-xs tabular-nums"
        >
          {verse}
        </text>
      )}
    </g>
  );
});

interface CentreProps {
  store: ChapterReadingStore;
  verses: readonly number[];
  from?: number;
  to?: number;
}

/** The verse or range under the pointer with its state, otherwise the count of the chapter. */
const Centre = memo(function Centre({ store, verses, from, to }: CentreProps) {
  const { t } = useTranslation();
  const count = useSyncExternalStore(
    store.subscribe,
    useCallback(() => verses.filter((verse) => store.isRead(verse)).length, [store, verses]),
  );
  const read = useSyncExternalStore(
    store.subscribe,
    useCallback(() => from !== undefined && store.isRead(from), [store, from]),
  );
  const value =
    from === undefined
      ? `${count} / ${verses.length}`
      : from === to
        ? t("reading.verseRing.verse", { verse: from })
        : t("reading.verseRing.range", { first: from, last: to });
  return (
    <>
      <span className="text-lg font-semibold tabular-nums">{value}</span>
      <span className="text-xs text-fg-muted">
        {from === undefined
          ? t("reading.ring.versesRead")
          : t(read ? "reading.verseRing.read" : "reading.verseRing.unread")}
      </span>
    </>
  );
});

interface PageButtonProps {
  label: string;
  icon: string;
  /** stays focusable, so that the keyboard focus is not lost on the last page */
  disabled: boolean;
  onClick: () => void;
}

function PageButton({ label, icon, disabled, onClick }: PageButtonProps) {
  return (
    <Button
      variant="inline"
      aria-label={label}
      aria-disabled={disabled || undefined}
      className="verse-ring-page pointer-events-auto hover:bg-surface-muted aria-disabled:cursor-default aria-disabled:opacity-40"
      onClick={onClick}
    >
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
        <path d={icon} />
      </svg>
    </Button>
  );
}
