import { type RefObject, useCallback, useEffect, useLayoutEffect, useRef } from "react";
import { placeRing, type RingPlace, type RingShape } from "./radial";

/**
 * What every ring around a button shares: its place inside the viewport, no scrolling below it, and closing with the
 * focus back on the button. Put `overlay` on the element that covers the viewport and `ring` on the ring's box.
 */
export function useRing(
  anchor: RefObject<HTMLElement | null>,
  shape: RingShape,
  onClose: () => void,
) {
  const overlay = useRef<HTMLDivElement>(null);
  const ring = useRef<HTMLDivElement>(null);
  const place = useRef<RingPlace>({ x: 0, y: 0, radius: 0 });
  const latestClose = useRef(onClose);
  latestClose.current = onClose;

  const close = useCallback(() => {
    latestClose.current();
    anchor.current?.focus({ preventScroll: true });
  }, [anchor]);

  useLayoutEffect(() => {
    const update = () => {
      const button = anchor.current?.getBoundingClientRect();
      const element = ring.current;
      if (!button || !element) return;
      const next = placeRing(
        { x: button.left + button.width / 2, y: button.top + button.height / 2 },
        {
          width: overlay.current?.clientWidth || window.innerWidth,
          height: overlay.current?.clientHeight || window.innerHeight,
        },
        shape,
      );
      place.current = next;
      element.style.setProperty("left", `${next.x - next.radius}px`);
      element.style.setProperty("top", `${next.y - next.radius}px`);
      element.style.setProperty("width", `${next.radius * 2}px`);
      element.style.setProperty("height", `${next.radius * 2}px`);
    };
    update();
    window.addEventListener("resize", update);
    return () => window.removeEventListener("resize", update);
  }, [anchor, shape]);

  // the ring describes what is on screen now, so the page must not scroll away below it
  useEffect(() => {
    const element = overlay.current;
    const stop = (event: Event) => event.preventDefault();
    element?.addEventListener("wheel", stop, { passive: false });
    return () => element?.removeEventListener("wheel", stop);
  }, []);

  return { overlay, ring, place, close };
}
