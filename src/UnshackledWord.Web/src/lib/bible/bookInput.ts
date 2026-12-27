/** Turning by wheel, trackpad, swipe and keys in the book view (roadmap 0040); zoom and panning (roadmap 0042). */
import { type RefObject, useEffect, useRef } from "react";
import { type BookZoom, type Point, stepZoom, wheelZoom } from "./bookZoom";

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
/** A mouse that moved less than this has clicked, not dragged. */
const DRAG_PX = 4;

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
  // "+" needs the shift key on many keyboards
  const shifted = event.shiftKey && event.key !== "+";
  if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || shifted) {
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

const ZOOM_KEYS: Record<string, -1 | 0 | 1> = { "+": 1, "-": -1, "0": 0 };

/**
 * Whether a mouse drag from here moves the zoomed page: from the page margins, and from the words of the original text.
 * Dragging over German words selects them for a note, and numbers and markers keep their own gestures.
 */
function pans(target: EventTarget | null): boolean {
  if (!(target instanceof Element) || target.closest(".book-margin")) return false;
  const line = target.closest(".book-line");
  // the nearest language: the document itself is `lang="de"` too
  if (line) return line.closest("[lang]")?.getAttribute("lang") !== "de";
  return !target.closest("button, a");
}

const middle = (a: Touch, b: Touch): Point => ({
  x: (a.clientX + b.clientX) / 2,
  y: (a.clientY + b.clientY) / 2,
});
const apart = (a: Touch, b: Touch) => Math.hypot(a.clientX - b.clientX, a.clientY - b.clientY);

/** Ctrl+wheel and pinch over the area zoom around the pointer or the fingers; the mouse drags a zoomed page. */
function listenZoom(element: HTMLElement, zoom: BookZoom): () => void {
  const onWheel = (event: WheelEvent) => {
    if (!event.ctrlKey) return;
    event.preventDefault(); // instead of the browser's zoom
    const at = { x: event.clientX, y: event.clientY };
    const delta = event.deltaMode === 1 ? event.deltaY * WHEEL_LINE_PX : event.deltaY;
    zoom.set(wheelZoom(zoom.get(), delta), { from: at, to: at });
  };

  let pinch: { distance: number; zoom: number; at: Point } | undefined;
  const onTouch = (event: TouchEvent) => {
    const [a, b] = [event.touches[0], event.touches[1]];
    if (!a || !b || event.touches.length !== 2) {
      pinch = undefined;
      return;
    }
    // `touch-action` still allows the browser's pinch at 100 %: cancelling the event replaces it
    if (event.cancelable) event.preventDefault();
    const at = middle(a, b);
    const distance = apart(a, b);
    if (!pinch || event.type !== "touchmove") {
      pinch = { distance, zoom: zoom.get(), at };
      return;
    }
    if (pinch.distance <= 0) return;
    zoom.set((pinch.zoom * distance) / pinch.distance, { from: pinch.at, to: at });
    // beyond the ends the fingers keep their relation to the page
    pinch = { distance, zoom: zoom.get(), at };
  };

  let drag: { id: number; x: number; y: number; moved: boolean } | undefined;
  const swallow = (event: Event) => {
    event.stopPropagation();
    event.preventDefault();
  };
  const onDown = (event: PointerEvent) => {
    element.removeEventListener("click", swallow, true);
    const mouse = event.pointerType === "mouse" && event.button === 0;
    if (!mouse || zoom.get() <= 1 || !pans(event.target)) return;
    event.preventDefault(); // no text selection
    element.focus({ preventScroll: true });
    drag = { id: event.pointerId, x: event.clientX, y: event.clientY, moved: false };
  };
  const onMove = (event: PointerEvent) => {
    if (!drag || event.pointerId !== drag.id) return;
    const dx = event.clientX - drag.x;
    const dy = event.clientY - drag.y;
    if (!drag.moved) {
      if (Math.hypot(dx, dy) < DRAG_PX) return;
      drag.moved = true;
      element.setPointerCapture?.(drag.id);
      element.toggleAttribute("data-panning", true);
    }
    element.scrollLeft -= dx;
    element.scrollTop -= dy;
    drag.x = event.clientX;
    drag.y = event.clientY;
  };
  const onUp = (event: PointerEvent) => {
    if (!drag || event.pointerId !== drag.id) return;
    // the click that ends a drag opens nothing
    if (drag.moved && event.type === "pointerup")
      element.addEventListener("click", swallow, { capture: true, once: true });
    element.removeAttribute("data-panning");
    drag = undefined;
  };

  element.addEventListener("wheel", onWheel, { passive: false });
  element.addEventListener("touchstart", onTouch, { passive: false });
  element.addEventListener("touchmove", onTouch, { passive: false });
  element.addEventListener("touchend", onTouch);
  element.addEventListener("touchcancel", onTouch);
  element.addEventListener("pointerdown", onDown);
  window.addEventListener("pointermove", onMove);
  window.addEventListener("pointerup", onUp);
  window.addEventListener("pointercancel", onUp);
  return () => {
    element.removeEventListener("wheel", onWheel);
    element.removeEventListener("touchstart", onTouch);
    element.removeEventListener("touchmove", onTouch);
    element.removeEventListener("touchend", onTouch);
    element.removeEventListener("touchcancel", onTouch);
    element.removeEventListener("pointerdown", onDown);
    element.removeEventListener("click", swallow, true);
    window.removeEventListener("pointermove", onMove);
    window.removeEventListener("pointerup", onUp);
    window.removeEventListener("pointercancel", onUp);
  };
}

/**
 * Calls `step` for the wheel and swipes on the area and for the arrow and page keys. A page that is too high scrolls
 * first and turns at its end; a sideways wheel or swipe turns at once. `arrow` may take `←` / `→` for itself.
 * While zoomed, wheel and swipes only move the page and `←` / `→` turn at once; `+`, `-` and `0` change `zoom`.
 */
export function useBookInput(
  area: RefObject<HTMLElement | null>,
  step: (step: Step) => void,
  arrow: ((step: Step) => boolean) | undefined,
  zoom: BookZoom,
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
      if (zoom.get() > 1) {
        gate(delta, true, Date.now()); // the rest of this gesture does not turn either
        return;
      }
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
        touch && event.touches.length === 1 && zoom.get() === 1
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
      if (!from || !touch || zoom.get() > 1) return;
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
      const size = ZOOM_KEYS[event.key];
      if (size !== undefined && !keysTaken(event)) {
        event.preventDefault();
        zoom.set(size === 0 ? 1 : stepZoom(zoom.get(), size));
        return;
      }
      const direction = KEYS[event.key];
      if (!direction || keysTaken(event)) return;
      event.preventDefault();
      if (event.key.startsWith("Arrow") && takes.current?.(direction)) return;
      // a zoomed page is moved by scrolling: its arrow keys turn at once
      const turns = zoom.get() > 1 && event.key.startsWith("Arrow");
      if (!turns && canScroll(element, direction)) {
        element.scrollTop += direction * element.clientHeight * KEY_SCROLL;
      } else {
        latest.current(direction);
      }
    };
    element.addEventListener("wheel", onWheel, { passive: false });
    element.addEventListener("touchstart", onStart, { passive: true });
    element.addEventListener("touchend", onEnd, { passive: true });
    window.addEventListener("keydown", onKey);
    const unlisten = listenZoom(element, zoom);
    return () => {
      unlisten();
      element.removeEventListener("wheel", onWheel);
      element.removeEventListener("touchstart", onStart);
      element.removeEventListener("touchend", onEnd);
      window.removeEventListener("keydown", onKey);
    };
  }, [area, zoom]);
}
