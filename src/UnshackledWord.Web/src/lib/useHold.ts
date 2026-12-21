import {
  type KeyboardEvent,
  type MouseEvent,
  type PointerEvent,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";

export const HOLD_MS = 420;
/** A finger that moves less than this still rests on the button. */
const SLIDE_PX = 12;
/** The click that follows a hold or an aborted tap must not count as a tap. */
const CLICK_SUPPRESS_MS = 500;
const VIBRATE_MS = 12;

export interface HoldActions {
  onTap: () => void;
  /** Hold, right click, menu key or arrow up; `keyboard` is true for the keys. */
  onHold: (keyboard: boolean) => void;
  /** The finger moves on after the hold without lifting. */
  onSlide: (point: { x: number; y: number }) => void;
  /** The finger lifts after sliding. */
  onRelease: () => void;
  /** The browser took the pointer away while sliding. */
  onCancel: () => void;
}

/** Tap versus hold on one button, with sliding on after the hold. Spread `handlers` on the button. */
export function useHold(actions: HoldActions) {
  const [holding, setHolding] = useState(false);
  const latest = useRef(actions);
  latest.current = actions;
  const gesture = useRef<{ id: number; x: number; y: number; held: boolean; slid: boolean }>(
    undefined,
  );
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const handledAt = useRef(Number.NEGATIVE_INFINITY);

  useEffect(() => () => clearTimeout(timer.current), []);

  const handlers = useMemo(() => {
    const end = () => {
      clearTimeout(timer.current);
      gesture.current = undefined;
      setHolding(false);
    };
    const suppressClick = () => {
      handledAt.current = performance.now();
    };
    return {
      onPointerDown: (event: PointerEvent<HTMLElement>) => {
        // Ctrl + click is the right click of a Mac
        if (event.button !== 0 || event.ctrlKey || gesture.current) return;
        event.currentTarget.setPointerCapture?.(event.pointerId);
        handledAt.current = Number.NEGATIVE_INFINITY;
        const current = {
          id: event.pointerId,
          x: event.clientX,
          y: event.clientY,
          held: false,
          slid: false,
        };
        gesture.current = current;
        setHolding(true);
        timer.current = setTimeout(() => {
          current.held = true;
          setHolding(false);
          navigator.vibrate?.(VIBRATE_MS);
          latest.current.onHold(false);
        }, HOLD_MS);
      },
      onPointerMove: (event: PointerEvent<HTMLElement>) => {
        const current = gesture.current;
        if (!current || current.id !== event.pointerId) return;
        const far = Math.hypot(event.clientX - current.x, event.clientY - current.y) > SLIDE_PX;
        if (current.held) {
          // the ring may open under a resting finger: nothing is chosen before the finger really moves
          current.slid ||= far;
          if (current.slid) latest.current.onSlide({ x: event.clientX, y: event.clientY });
        } else if (far) {
          end();
          suppressClick();
        }
      },
      onPointerUp: (event: PointerEvent<HTMLElement>) => {
        const current = gesture.current;
        if (!current || current.id !== event.pointerId) return;
        end();
        if (!current.held) return;
        suppressClick();
        if (current.slid) latest.current.onRelease();
      },
      onPointerCancel: (event: PointerEvent<HTMLElement>) => {
        const current = gesture.current;
        if (!current || current.id !== event.pointerId) return;
        end();
        suppressClick();
        if (current.held) latest.current.onCancel();
      },
      onClick: (event: MouseEvent<HTMLElement>) => {
        // detail 0: keyboard or assistive technology
        if (event.detail !== 0 && performance.now() - handledAt.current < CLICK_SUPPRESS_MS) return;
        latest.current.onTap();
      },
      onContextMenu: (event: MouseEvent<HTMLElement>) => {
        event.preventDefault();
        // a long touch fires this too, but its timer opens the ring already
        if (!gesture.current) latest.current.onHold(event.button !== 2 && !event.ctrlKey);
      },
      onKeyDown: (event: KeyboardEvent<HTMLElement>) => {
        if (event.key !== "ArrowUp") return;
        event.preventDefault();
        latest.current.onHold(true);
      },
    };
  }, []);

  return { holding, handlers };
}
