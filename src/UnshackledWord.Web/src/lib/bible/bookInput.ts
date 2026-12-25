/** Turning by wheel, trackpad, swipe and keys in the book view (roadmap 0040). */
import { type RefObject, useEffect, useRef } from "react";

export const WHEEL_LOCK_MS = 350;
/** A wheel stream with shorter breaks than this is still the gesture that turned (trackpad momentum). */
const GESTURE_PAUSE_MS = 100;
const WHEEL_THRESHOLD = 60;
/** Height of a line for wheels that report lines. */
const WHEEL_LINE_PX = 40;
const SWIPE_PX = 50;
const SWIPE_RATIO = 1.5;
/** A key scrolls a page that is too high by this share of the area. */
const KEY_SCROLL = 0.9;

type Step = -1 | 1;

export type WheelAction = Step | "native" | "ignore";

/** One gesture turns once. `inner`: the area can still scroll that way, which also uses up the gesture. */
export function createWheelGate() {
  let sum = 0;
  let last = Number.NEGATIVE_INFINITY;
  let lockedAt: number | undefined;
  return (delta: number, inner: boolean, now: number): WheelAction => {
    const gap = now - last;
    last = now;
    if (inner) {
      sum = 0;
      lockedAt = now;
      return "native";
    }
    if (lockedAt !== undefined) {
      if (now - lockedAt < WHEEL_LOCK_MS || gap < GESTURE_PAUSE_MS) return "ignore";
      lockedAt = undefined;
    }
    if (gap >= WHEEL_LOCK_MS || Math.sign(delta) !== Math.sign(sum)) sum = 0;
    sum += delta;
    if (Math.abs(sum) <= WHEEL_THRESHOLD) return "ignore";
    const step = sum > 0 ? 1 : -1;
    sum = 0;
    lockedAt = now;
    return step;
  };
}

const canScroll = (area: HTMLElement, step: Step) =>
  step > 0 ? area.scrollTop + area.clientHeight < area.scrollHeight - 1 : area.scrollTop > 1;

const KEYS: Record<string, Step> = { ArrowLeft: -1, ArrowRight: 1, PageUp: -1, PageDown: 1 };

/** Keys belong to a field that is typed in, and to an open dialog or menu. */
function keysTaken(event: KeyboardEvent): boolean {
  if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) {
    return true;
  }
  const target = event.target;
  if (
    target instanceof Element &&
    target.closest('input, textarea, select, [contenteditable]:not([contenteditable="false"])')
  ) {
    return true;
  }
  // the list of a side panel scrolls with the page keys
  if (event.key.startsWith("Page") && target instanceof Element && target.closest(".book-panel")) {
    return true;
  }
  // the word detail is not modal: the keys stay with the book
  return !!document.querySelector(
    'dialog[open], [role="dialog"]:not(.word-flyout-card, [data-study-sheet]), [role="menu"]',
  );
}

/**
 * Calls `step` for the wheel and swipes on the area and for the arrow and page keys. A page that is too high scrolls
 * first and turns at its end; a sideways wheel or swipe turns at once. `arrow` may take `←` / `→` for itself.
 */
export function useBookInput(
  area: RefObject<HTMLElement | null>,
  step: (step: Step) => void,
  arrow?: (step: Step) => boolean,
) {
  const latest = useRef(step);
  latest.current = step;
  const takes = useRef(arrow);
  takes.current = arrow;
  useEffect(() => {
    const element = area.current;
    if (!element) return;
    const gate = createWheelGate();
    const onWheel = (event: WheelEvent) => {
      if (event.ctrlKey) return; // zoom
      const sideways = Math.abs(event.deltaX) > Math.abs(event.deltaY);
      const raw = sideways ? event.deltaX : event.deltaY;
      if (raw === 0) return;
      const delta = event.deltaMode === 1 ? raw * WHEEL_LINE_PX : raw;
      const inner = !sideways && canScroll(element, delta > 0 ? 1 : -1);
      const action = gate(delta, inner, Date.now());
      if (action === "native") return;
      event.preventDefault();
      if (action !== "ignore") latest.current(action);
    };
    let from: { x: number; y: number; up: boolean; down: boolean } | undefined;
    const onStart = (event: TouchEvent) => {
      const touch = event.touches[0];
      from =
        touch && event.touches.length === 1
          ? {
              x: touch.clientX,
              y: touch.clientY,
              up: canScroll(element, -1),
              down: canScroll(element, 1),
            }
          : undefined;
    };
    const onEnd = (event: TouchEvent) => {
      const touch = event.changedTouches[0];
      if (!from || !touch) return;
      const dx = touch.clientX - from.x;
      const dy = touch.clientY - from.y;
      if (Math.abs(dx) > SWIPE_PX && Math.abs(dx) > SWIPE_RATIO * Math.abs(dy)) {
        latest.current(dx < 0 ? 1 : -1);
      } else if (Math.abs(dy) > SWIPE_PX && Math.abs(dy) > SWIPE_RATIO * Math.abs(dx)) {
        // at the end of a page that scrolls, one more swipe turns
        const scrolls = element.scrollHeight > element.clientHeight + 1;
        if (scrolls && !(dy < 0 ? from.down : from.up)) latest.current(dy < 0 ? 1 : -1);
      }
      from = undefined;
    };
    const onKey = (event: KeyboardEvent) => {
      const direction = KEYS[event.key];
      if (!direction || keysTaken(event)) return;
      event.preventDefault();
      if (event.key.startsWith("Arrow") && takes.current?.(direction)) return;
      if (canScroll(element, direction)) {
        element.scrollTop += direction * element.clientHeight * KEY_SCROLL;
      } else {
        latest.current(direction);
      }
    };
    element.addEventListener("wheel", onWheel, { passive: false });
    element.addEventListener("touchstart", onStart, { passive: true });
    element.addEventListener("touchend", onEnd, { passive: true });
    window.addEventListener("keydown", onKey);
    return () => {
      element.removeEventListener("wheel", onWheel);
      element.removeEventListener("touchstart", onStart);
      element.removeEventListener("touchend", onEnd);
      window.removeEventListener("keydown", onKey);
    };
  }, [area]);
}
