import { describe, expect, it } from "vitest";
import { placeRing, RING_OUTER, ringSegment, segmentAt } from "./radial";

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
