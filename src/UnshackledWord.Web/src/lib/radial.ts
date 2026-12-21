/** Geometry of the donuts around a button (RadialMenu, VerseRing), in viewBox units (one unit = one pixel at full size). */
export const RING_OUTER = 132;
export const RING_INNER = 62;
/** Distance a ring keeps from the viewport edge. */
const EDGE_GAP = 10;
const FULL = 2 * Math.PI;

export interface RingShape {
  /** outer radius of the whole ring; the viewBox is twice as wide */
  size: number;
  /** outer and inner radius of the segments */
  outer: number;
  inner: number;
  /** share of a segment that segment 0 is turned from the top: 0 = centred there, 0.5 = begins there */
  turn: number;
  /** angle left free on both sides of a segment */
  gap: number;
}

export const ACTION_RING: RingShape = {
  size: RING_OUTER,
  outer: RING_OUTER,
  inner: RING_INNER,
  turn: 0,
  gap: 0,
};
/** Wide enough for 40 segments of about 24 px, and still inside a phone 375 px wide. */
export const VERSE_RING: RingShape = { size: 176, outer: 172, inner: 130, turn: 0.5, gap: 0.012 };

export interface Point {
  x: number;
  y: number;
}

export interface RingPlace extends Point {
  /** outer radius in pixels around the centre (viewport coordinates); smaller than the shape only in a small viewport */
  radius: number;
}

export const clamp = (value: number, min: number, max: number) =>
  Math.min(Math.max(value, min), max);

/** The ring opens around `anchor` and is pushed inwards until it is fully inside the viewport. */
export function placeRing(
  anchor: Point,
  viewport: { width: number; height: number },
  shape: RingShape = ACTION_RING,
): RingPlace {
  const radius = Math.max(
    0,
    Math.min(shape.size, Math.min(viewport.width, viewport.height) / 2 - EDGE_GAP),
  );
  const margin = radius + EDGE_GAP;
  return {
    x: clamp(anchor.x, margin, viewport.width - margin),
    y: clamp(anchor.y, margin, viewport.height - margin),
    radius,
  };
}

/** Clockwise angle from the top (0 up to a full turn) and distance from the centre in viewBox units. */
export function polarAt(place: RingPlace, point: Point, shape: RingShape = ACTION_RING) {
  const dx = point.x - place.x;
  const dy = point.y - place.y;
  return {
    angle: (Math.atan2(dx, -dy) + FULL) % FULL,
    distance: (Math.hypot(dx, dy) * shape.size) / place.radius,
  };
}

/** Index of the segment under a viewport point; undefined in the centre and outside the ring. */
export function segmentAt(
  place: RingPlace,
  point: Point,
  count: number,
  shape: RingShape = ACTION_RING,
): number | undefined {
  const { angle, distance } = polarAt(place, point, shape);
  if (!(distance <= shape.size && distance >= shape.inner)) return undefined;
  const step = FULL / count;
  return Math.min(count - 1, Math.floor(((angle + (0.5 - shape.turn) * step) % FULL) / step));
}

/**
 * Follows a drag round the ring: `raw` (0 up to a full turn) becomes the angle nearest to `previous`. Beyond the top it
 * leaves that range instead of starting over, so the first and the last segment are never neighbours.
 */
export function followAngle(previous: number, raw: number): number {
  const turn = (((raw - previous + Math.PI) % FULL) + FULL) % FULL;
  return previous + turn - Math.PI;
}

/** Path of segment `index` and the point its icon and text are centred on. */
export function ringSegment(index: number, count: number, shape: RingShape = ACTION_RING) {
  const { size, outer, inner, turn, gap } = shape;
  const step = FULL / count;
  const middle = (index + turn) * step;
  const point = (radius: number, angle: number) => {
    const { x, y } = ringPoint(radius, angle, size);
    return `${x.toFixed(2)} ${y.toFixed(2)}`;
  };
  const from = middle - step / 2 + gap;
  const to = middle + step / 2 - gap;
  const large = to - from > Math.PI ? 1 : 0;
  const path = `M${point(outer, from)}A${outer} ${outer} 0 ${large} 1 ${point(outer, to)}L${point(inner, to)}A${inner} ${inner} 0 ${large} 0 ${point(inner, from)}Z`;
  return { path, middle, centre: ringPoint((outer + inner) / 2, middle, size) };
}

/** Point at a clockwise angle from the top, in the viewBox of a ring of this size. */
export const ringPoint = (radius: number, angle: number, size: number): Point => ({
  x: size + radius * Math.sin(angle),
  y: size - radius * Math.cos(angle),
});
