import { describe, expect, it } from "vitest";
import { followAngle, placeRing, RING_OUTER, ringSegment, segmentAt, VERSE_RING } from "./radial";

describe("placeRing", () => {
  const phone = { width: 360, height: 640 };
  // centre of the 64 px button, 16 px from the edges, for left / centre / right
  it.each([48, 180, 312])("keeps the ring inside the viewport for a button at x = %i", (x) => {
    const place = placeRing({ x, y: 592 }, phone);
    expect(place.radius).toBe(RING_OUTER);
    expect(place.x - place.radius).toBeGreaterThanOrEqual(0);
    expect(place.x + place.radius).toBeLessThanOrEqual(phone.width);
    expect(place.y + place.radius).toBeLessThanOrEqual(phone.height);
  });

  it("stays around the button where there is room", () => {
    expect(placeRing({ x: 500, y: 400 }, { width: 1000, height: 800 })).toMatchObject({
      x: 500,
      y: 400,
    });
  });

  it("shrinks in a viewport smaller than the ring", () => {
    const place = placeRing({ x: 300, y: 170 }, { width: 320, height: 180 });
    expect(place.radius).toBe(80);
    expect(place.y).toBe(90);
  });
});

describe("segments", () => {
  const place = { x: 200, y: 300, radius: RING_OUTER };

  it.each([3, 4, 5, 6, 7, 8])("finds each of %i segments at its own centre", (count) => {
    for (let index = 0; index < count; index++) {
      const { centre } = ringSegment(index, count);
      const point = { x: place.x + centre.x - RING_OUTER, y: place.y + centre.y - RING_OUTER };
      expect(segmentAt(place, point, count)).toBe(index);
    }
  });

  it("finds nothing in the centre and outside", () => {
    expect(segmentAt(place, { x: 200, y: 300 }, 4)).toBeUndefined();
    expect(segmentAt(place, { x: 200, y: 160 }, 4)).toBeUndefined();
  });

  it("starts on top and goes clockwise, also just left of the top", () => {
    expect(segmentAt(place, { x: 190, y: 200 }, 4)).toBe(0);
    expect(segmentAt(place, { x: 300, y: 300 }, 4)).toBe(1);
    expect(segmentAt(place, { x: 200, y: 400 }, 4)).toBe(2);
    expect(segmentAt(place, { x: 100, y: 300 }, 4)).toBe(3);
  });
});

describe("verse ring", () => {
  // the button of a 375 px wide phone at the right edge
  const place = placeRing({ x: 327, y: 619 }, { width: 375, height: 667 }, VERSE_RING);

  it("stays inside a 375 px wide viewport at full size", () => {
    expect(place.radius).toBe(VERSE_RING.size);
    expect(place.x - place.radius).toBeGreaterThanOrEqual(0);
    expect(place.x + place.radius).toBeLessThanOrEqual(375);
    expect(place.y + place.radius).toBeLessThanOrEqual(667);
  });

  it.each([1, 2, 12, 16, 36, 40])("finds each of %i segments at its own centre", (count) => {
    for (let index = 0; index < count; index++) {
      const { centre } = ringSegment(index, count, VERSE_RING);
      const point = {
        x: place.x + centre.x - VERSE_RING.size,
        y: place.y + centre.y - VERSE_RING.size,
      };
      expect(segmentAt(place, point, count, VERSE_RING)).toBe(index);
    }
  });

  it("keeps 40 segments wide enough to hit; the first begins at the top", () => {
    const width = (count: number) =>
      (2 * Math.PI * VERSE_RING.inner) / count - 2 * VERSE_RING.gap * VERSE_RING.inner;
    expect(width(40)).toBeGreaterThan(17);
    expect((2 * Math.PI * VERSE_RING.outer) / 40).toBeGreaterThan(24);
    const top = place.y - 150;
    expect(segmentAt(place, { x: place.x + 2, y: top }, 40, VERSE_RING)).toBe(0);
    expect(segmentAt(place, { x: place.x - 2, y: top }, 40, VERSE_RING)).toBe(39);
  });

  it("follows an angle beyond the top in both directions", () => {
    const full = 2 * Math.PI;
    expect(followAngle(0.1, full - 0.1)).toBeCloseTo(-0.1);
    expect(followAngle(-0.1, 0.1)).toBeCloseTo(0.1);
    expect(followAngle(full - 0.1, 0.1)).toBeCloseTo(full + 0.1);
    expect(followAngle(1, 1.5)).toBeCloseTo(1.5);
  });
});
