import { type MouseEvent, type PointerEvent, useEffect, useMemo, useRef } from "react";

export interface RangePaintTarget {
  isRead: (verse: number) => boolean;
  preview: (from: number, to: number, read: boolean) => void;
  cancelPreview: () => void;
  mark: (verses: readonly number[], read: boolean) => void;
}

/** Attribute of the element that starts a drag; its value is the verse. */
export const PAINT_HANDLE = "data-paint-verse";
/** Attribute of the (larger) element that counts as the verse while dragging. */
export const PAINT_ROW = "data-verse";

const EDGE_PX = 64;
const EDGE_STEP_PX = 8;
/** The click that follows a handled pointer gesture must not toggle again. */
export const CLICK_SUPPRESS_MS = 500;

const verseOf = (element: Element | null | undefined, attribute: string) => {
  const value = element?.closest(`[${attribute}]`)?.getAttribute(attribute);
  return value ? Number(value) : undefined;
};

const between = (verses: readonly number[], a: number, b: number) =>
  verses.filter((v) => v >= Math.min(a, b) && v <= Math.max(a, b));

/**
 * Tick verses by tap, drag or Shift + click. Spread the handlers on the element around the verses: the first verse decides
 * whether the drag marks or unmarks, the pointer decides how far. Near the window edge the page scrolls along.
 */
export function useRangePaint(
  target: RangePaintTarget | undefined,
  verses: readonly number[],
  row = PAINT_ROW,
) {
  const drag = useRef<{ from: number; to: number; read: boolean; x: number; y: number }>(undefined);
  const last = useRef<number>(undefined);
  const handledAt = useRef(Number.NEGATIVE_INFINITY);
  const frame = useRef(0);

  // another chapter: a drag and the anchor of Shift + click end
  useEffect(() => {
    return () => {
      cancelAnimationFrame(frame.current);
      if (drag.current) target?.cancelPreview();
      drag.current = undefined;
      last.current = undefined;
    };
  }, [target]);

  return useMemo(() => {
    if (!target) return {};

    const follow = () => {
      const d = drag.current;
      if (!d) return;
      const verse = verseOf(document.elementFromPoint?.(d.x, d.y), row);
      if (verse === undefined || verse === d.to) return;
      d.to = verse;
      target.preview(d.from, d.to, d.read);
    };
    const autoScroll = () => {
      const d = drag.current;
      if (!d) return;
      const step =
        d.y > window.innerHeight - EDGE_PX ? EDGE_STEP_PX : d.y < EDGE_PX ? -EDGE_STEP_PX : 0;
      if (step !== 0) {
        window.scrollBy(0, step);
        follow();
      }
      frame.current = requestAnimationFrame(autoScroll);
    };
    const finish = () => {
      const d = drag.current;
      cancelAnimationFrame(frame.current);
      drag.current = undefined;
      handledAt.current = performance.now();
      return d;
    };

    return {
      onPointerDown: (event: PointerEvent<HTMLElement>) => {
        const handle = (event.target as Element).closest(`[${PAINT_HANDLE}]`);
        const verse = verseOf(handle, PAINT_HANDLE);
        if (verse === undefined || event.button !== 0 || drag.current) return;
        const extend = event.shiftKey && last.current !== undefined;
        const from = extend ? (last.current as number) : verse;
        const read = extend || !target.isRead(verse);
        drag.current = { from, to: verse, read, x: event.clientX, y: event.clientY };
        handle?.setPointerCapture?.(event.pointerId);
        target.preview(from, verse, read);
        frame.current = requestAnimationFrame(autoScroll);
      },
      onPointerMove: (event: PointerEvent<HTMLElement>) => {
        if (!drag.current) return;
        drag.current.x = event.clientX;
        drag.current.y = event.clientY;
        follow();
      },
      onPointerUp: () => {
        if (!drag.current) return;
        const d = finish();
        if (!d) return;
        last.current = d.to;
        target.mark(between(verses, d.from, d.to), d.read);
      },
      onPointerCancel: () => {
        if (!drag.current) return;
        finish();
        target.cancelPreview();
      },
      // keyboard and assistive technology: a click without a pointer gesture before it
      onClick: (event: MouseEvent<HTMLElement>) => {
        const verse = verseOf(event.target as Element, PAINT_HANDLE);
        if (verse === undefined) return;
        if (event.detail !== 0 && performance.now() - handledAt.current < CLICK_SUPPRESS_MS) return;
        last.current = verse;
        target.mark([verse], !target.isRead(verse));
      },
    };
  }, [target, verses, row]);
}
