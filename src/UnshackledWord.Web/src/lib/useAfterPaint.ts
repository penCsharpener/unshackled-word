import { startTransition, useCallback, useEffect, useRef } from "react";

/**
 * Calls `report` once the next frame has been painted, as a transition; a newer call replaces a waiting one. For what
 * follows a change on screen and must not hold it back. `report` is stable.
 */
export function useAfterPaint<A extends unknown[]>(
  report: (...args: A) => void,
): (...args: A) => void {
  const waiting = useRef<{ frame: number; timer?: number }>(undefined);
  const cancel = useCallback(() => {
    if (!waiting.current) return;
    cancelAnimationFrame(waiting.current.frame);
    clearTimeout(waiting.current.timer);
    waiting.current = undefined;
  }, []);
  useEffect(() => cancel, [cancel]);
  return useCallback(
    (...args: A) => {
      cancel();
      const next: { frame: number; timer?: number } = { frame: 0 };
      waiting.current = next;
      // a frame callback runs before the paint, a timer set in it after
      next.frame = requestAnimationFrame(() => {
        next.timer = window.setTimeout(() => startTransition(() => report(...args)));
      });
    },
    [cancel, report],
  );
}
