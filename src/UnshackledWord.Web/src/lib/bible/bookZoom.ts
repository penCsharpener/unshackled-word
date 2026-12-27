/**
 * Zoom of the book view (roadmap 0042): a factor on the font size chosen for the stage, so it moves neither lines nor
 * pages. Pure apart from the small store: the view and the page bar subscribe to it, nothing else renders on a change.
 */

export const ZOOM_STEPS = [1, 1.25, 1.5, 2, 2.5, 3] as const;
export const MAX_ZOOM = 3;
/** A wheel event counts at most this far: one notch of a mouse wheel zooms by about a quarter. */
const WHEEL_ZOOM_MAX_DELTA = 25;

export interface Point {
  x: number;
  y: number;
}

/** What was under `from` on the screen is to be under `to` afterwards. */
export interface ZoomAnchor {
  from: Point;
  to: Point;
}

export function clampZoom(zoom: number): number {
  // close to the ends is the end: a pinch back must really reach 100 %
  if (!(zoom > 1.005)) return 1;
  return Math.min(MAX_ZOOM, zoom);
}

/** The next fixed step above or below, also from a size in between. */
export function stepZoom(zoom: number, step: -1 | 1): number {
  const next =
    step > 0
      ? ZOOM_STEPS.find((value) => value > zoom + 0.001)
      : ZOOM_STEPS.findLast((value) => value < zoom - 0.001);
  return next ?? (step > 0 ? MAX_ZOOM : 1);
}

/** Ctrl+wheel and the trackpad pinch: `delta` in px, negative enlarges. */
export function wheelZoom(zoom: number, delta: number): number {
  const limited = Math.max(-WHEEL_ZOOM_MAX_DELTA, Math.min(WHEEL_ZOOM_MAX_DELTA, delta));
  return clampZoom(zoom * Math.exp(-limited / 100));
}

/**
 * How far to scroll so that the content at `anchor.from` of the sheet's box `before` lies at `anchor.to`, with its box
 * `after` the change.
 */
export function anchorShift(
  before: { left: number; top: number; width: number; height: number },
  after: { left: number; top: number; width: number; height: number },
  anchor: ZoomAnchor,
): Point {
  const share = (at: number, start: number, size: number) => (size > 0 ? (at - start) / size : 0);
  return {
    x: after.left + share(anchor.from.x, before.left, before.width) * after.width - anchor.to.x,
    y: after.top + share(anchor.from.y, before.top, before.height) * after.height - anchor.to.y,
  };
}

export interface BookZoom {
  get: () => number;
  /** `anchor` keeps a point of the page in place; without one the middle of the view stays. */
  set: (zoom: number, anchor?: ZoomAnchor) => void;
  subscribe: (listener: (zoom: number, anchor?: ZoomAnchor) => void) => () => void;
}

export function createBookZoom(): BookZoom {
  let zoom = 1;
  const listeners = new Set<(zoom: number, anchor?: ZoomAnchor) => void>();
  return {
    get: () => zoom,
    set: (value, anchor) => {
      const next = clampZoom(value);
      const moved =
        !!anchor && (anchor.from.x !== anchor.to.x || anchor.from.y !== anchor.to.y) && next > 1;
      if (next === zoom && !moved) return;
      zoom = next;
      for (const listener of listeners) listener(next, anchor);
    },
    subscribe: (listener) => {
      listeners.add(listener);
      return () => {
        listeners.delete(listener);
      };
    },
  };
}
