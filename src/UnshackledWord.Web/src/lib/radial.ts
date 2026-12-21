/** Geometry of the donut menu (RadialMenu), in the units of its viewBox (one unit = one pixel at full size). */
export const RING_OUTER = 132;
export const RING_INNER = 62;
export const RING_SIZE = RING_OUTER * 2;
/** Distance the ring keeps from the viewport edge. */
const EDGE_GAP = 10;

export interface RingPlace {
  /** centre in viewport coordinates */
  x: number;
  y: number;
  /** outer radius in pixels; smaller than RING_OUTER only where the viewport is too small */
  radius: number;
}

const clamp = (value: number, min: number, max: number) => Math.min(Math.max(value, min), max);

/** The ring opens around `anchor` and is pushed inwards until it is fully inside the viewport. */
export function placeRing(
  anchor: { x: number; y: number },
  viewport: { width: number; height: number },
): RingPlace {
  const radius = Math.max(
    0,
    Math.min(RING_OUTER, Math.min(viewport.width, viewport.height) / 2 - EDGE_GAP),
  );
  const margin = radius + EDGE_GAP;
  return {
    x: clamp(anchor.x, margin, viewport.width - margin),
    y: clamp(anchor.y, margin, viewport.height - margin),
    radius,
  };
}

/** Index of the segment under a viewport point; undefined in the centre and outside the ring. Segment 0 is on top. */
export function segmentAt(
  place: RingPlace,
  point: { x: number; y: number },
  count: number,
): number | undefined {
  const dx = point.x - place.x;
  const dy = point.y - place.y;
  const distance = Math.hypot(dx, dy);
  if (distance > place.radius || distance < (place.radius * RING_INNER) / RING_OUTER) {
    return undefined;
  }
  const step = (2 * Math.PI) / count;
  const angle = (Math.atan2(dx, -dy) + 2 * Math.PI + step / 2) % (2 * Math.PI);
  return Math.min(count - 1, Math.floor(angle / step));
}

/** Path of segment `index` and the point its icon and text are centred on. */
export function ringSegment(index: number, count: number) {
  const step = (2 * Math.PI) / count;
  const middle = index * step;
  const at = (radius: number, angle: number) => ({
    x: RING_OUTER + radius * Math.sin(angle),
    y: RING_OUTER - radius * Math.cos(angle),
  });
  const point = (radius: number, angle: number) => {
    const { x, y } = at(radius, angle);
    return `${x.toFixed(2)} ${y.toFixed(2)}`;
  };
  const from = middle - step / 2;
  const to = middle + step / 2;
  const path = `M${point(RING_OUTER, from)}A${RING_OUTER} ${RING_OUTER} 0 0 1 ${point(RING_OUTER, to)}L${point(RING_INNER, to)}A${RING_INNER} ${RING_INNER} 0 0 0 ${point(RING_INNER, from)}Z`;
  return { path, centre: at((RING_OUTER + RING_INNER) / 2, middle) };
}
