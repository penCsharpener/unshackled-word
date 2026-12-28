import {
  type MouseEvent as ReactMouseEvent,
  type PointerEvent as ReactPointerEvent,
  useEffect,
  useRef,
  useState,
} from "react";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import type { WordPoint, WordSelection } from "@/lib/notes/selection";

/** Touch: holding a word this long marks it as the first word of a note selection. */
const LONG_PRESS_MS = 500;
/** A touch that moves further than this (px) is a scroll, not a long press. */
const LONG_PRESS_SLOP = 10;
/** After a drag or a long press the click that follows must not open the word detail. */
const CLICK_SUPPRESS_MS = 400;

/**
 * Word selection for notes (roadmap 0023.2f), the same in both reader views: mouse drag or click, shift-click; touch:
 * long-press, then tap the last word; keyboard: Shift+Enter on the first and on the last word (roadmap 0044.6f), the
 * popup takes the focus and gets it back to that word when it goes. `canExtend` limits how far a selection reaches.
 */
export function useNoteSelection(
  words: WordSelectionStore,
  canExtend: (from: WordPoint, to: WordPoint) => boolean = () => true,
) {
  const [selection, setSelection] = useState<WordSelection>();
  const [dragging, setDragging] = useState(false);
  const dragFrom = useRef<WordPoint>(undefined);
  const dragged = useRef(false);
  const lastClicked = useRef<WordPoint>(undefined);
  /** a drag swallows the next word click, a long press only the click on the pressed word */
  const suppressClick = useRef<{ until: number; point?: WordPoint }>({ until: 0 });
  const longPress = useRef<{
    timer?: ReturnType<typeof setTimeout>;
    x: number;
    y: number;
    /** the word whose long press marked it */
    fired?: WordPoint;
    /** the last press on a word was a touch */
    touch: boolean;
  }>({ x: 0, y: 0, touch: false });
  /** keyboard selection: the popup still has to take the focus, and the word it goes back to */
  const keyboard = useRef<{ focusPopup: boolean; returnTo?: HTMLElement }>({ focusPopup: false });
  useEffect(() => {
    const state = keyboard.current;
    if (!selection) {
      // only a focus that went with the popup; a click elsewhere keeps its own
      if (state.returnTo?.isConnected && document.activeElement === document.body) {
        state.returnTo.focus();
      }
      state.returnTo = undefined;
      state.focusPopup = false;
    } else if (state.focusPopup) {
      state.focusPopup = false;
      document.querySelector<HTMLElement>("[data-note-selection] button")?.focus();
    }
  }, [selection]);
  useEffect(() => {
    const press = longPress.current;
    function onUp() {
      clearTimeout(press.timer);
      if (dragged.current || press.fired) {
        suppressClick.current = { until: Date.now() + CLICK_SUPPRESS_MS, point: press.fired };
      }
      press.fired = undefined;
      dragFrom.current = undefined;
      dragged.current = false;
      setDragging(false);
    }
    window.addEventListener("pointerup", onUp);
    window.addEventListener("pointercancel", onUp);
    return () => {
      window.removeEventListener("pointerup", onUp);
      window.removeEventListener("pointercancel", onUp);
      clearTimeout(press.timer);
    };
  }, []);
  // a press outside the words and the selection action clears the selection
  useEffect(() => {
    if (!selection) return;
    function onDown(event: PointerEvent) {
      if (
        event.target instanceof Element &&
        event.target.closest("[data-word-trigger], [data-note-selection]")
      ) {
        return;
      }
      setSelection(undefined);
    }
    window.addEventListener("pointerdown", onDown);
    return () => window.removeEventListener("pointerdown", onDown);
  }, [selection]);

  function pointerDown(event: ReactPointerEvent, point: WordPoint) {
    longPress.current.touch = event.pointerType === "touch";
    if (event.pointerType === "touch") {
      const press = longPress.current;
      clearTimeout(press.timer);
      press.x = event.clientX;
      press.y = event.clientY;
      press.fired = undefined;
      press.timer = setTimeout(() => {
        press.fired = point;
        words.close();
        setSelection({ anchor: point, focus: point, pending: true });
      }, LONG_PRESS_MS);
      return;
    }
    if (event.button !== 0 || event.shiftKey) return;
    dragFrom.current = point;
    dragged.current = false;
  }
  function pointerMove(event: ReactPointerEvent) {
    if (event.pointerType !== "touch") return;
    const press = longPress.current;
    const moved = Math.abs(event.clientX - press.x) + Math.abs(event.clientY - press.y);
    if (moved > LONG_PRESS_SLOP) clearTimeout(press.timer);
  }
  function pointerEnter(event: ReactPointerEvent, point: WordPoint) {
    const from = dragFrom.current;
    if (!from || event.pointerType === "touch" || (event.buttons & 1) === 0) return;
    if (!dragged.current && from.verse === point.verse && from.index === point.index) return;
    if (!canExtend(from, point)) return;
    if (!dragged.current) {
      dragged.current = true;
      setDragging(true);
      words.close();
    }
    window.getSelection()?.removeAllRanges();
    setSelection({ anchor: from, focus: point });
  }
  /** The click that ends a drag or a long press: nothing follows from it. */
  function isSuppressed(point: WordPoint): boolean {
    const suppress = suppressClick.current;
    return (
      Date.now() < suppress.until &&
      (!suppress.point ||
        (suppress.point.verse === point.verse && suppress.point.index === point.index))
    );
  }
  /** A click on a word; true when it was one of the selection and the word detail stays closed. */
  function clickSelect(event: ReactMouseEvent, point: WordPoint, reanchoring: boolean): boolean {
    // Shift+Enter: a click without a pointer (detail 0)
    if (event.shiftKey && event.detail === 0) {
      words.close();
      const word = event.currentTarget as HTMLElement;
      if (selection?.pending && canExtend(selection.anchor, point)) {
        keyboard.current = { focusPopup: true, returnTo: word };
        setSelection({ anchor: selection.anchor, focus: point });
      } else {
        keyboard.current = { focusPopup: false, returnTo: word };
        setSelection({ anchor: point, focus: point, pending: true });
      }
      return true;
    }
    if (selection?.pending && canExtend(selection.anchor, point)) {
      setSelection({ anchor: selection.anchor, focus: point });
      return true;
    }
    const from = lastClicked.current;
    if (event.shiftKey && from && canExtend(from, point)) {
      words.close();
      setSelection({ anchor: from, focus: point });
      return true;
    }
    lastClicked.current = point;
    if (reanchoring) {
      setSelection({ anchor: point, focus: point });
      return true;
    }
    setSelection(undefined);
    return false;
  }

  return {
    selection,
    setSelection,
    dragging,
    pointerDown,
    pointerMove,
    pointerEnter,
    isSuppressed,
    clickSelect,
    contextMenu: (event: ReactMouseEvent) => {
      // a long press marks the word instead of opening the system menu
      if (longPress.current.touch) event.preventDefault();
    },
    isTouch: () => longPress.current.touch,
    reset: () => {
      setSelection(undefined);
      lastClicked.current = undefined;
    },
  };
}
