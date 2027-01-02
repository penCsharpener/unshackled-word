import { describe, expect, it } from "vitest";
import basemap from "@/assets/maps/basemap.json";
import { type MapPlace, mapSectionOf, projectionOf } from "./places";

const at = (longitude: number, latitude: number, radiusMeters?: number): MapPlace => ({
  key: "x",
  name: "X",
  longitude,
  latitude,
  pointKind: radiusMeters ? "center" : "point",
  radiusMeters,
});

describe("mapSectionOf", () => {
  it.each([
    ["Jerusalem", at(35.234, 31.777), "israel"],
    ["Babylon", at(44.422, 32.543), "orient"],
    ["Rome", at(12.485, 41.892), "orient"],
    ["Spain", at(-4.35, 40.21), undefined],
    ["a search area that leaves Israel", at(35.2, 31.7, 200_000), "orient"],
  ])("%s", (_, place, section) => {
    expect(mapSectionOf(place)).toBe(section);
  });
});

describe("projectionOf", () => {
  it("puts the corners at the corners and keeps a circle round in the middle", () => {
    const { width, height, position, radii } = projectionOf("israel");
    expect(position({ longitude: 33.8, latitude: 33.9 })).toEqual({ x: 0, y: 0 });
    expect(position({ longitude: 37, latitude: 30.2 })).toEqual({ x: 1, y: 1 });
    expect(height).toBeCloseTo(3700);
    expect(width).toBeLessThan(3200);
    const { rx, ry } = radii((30.2 + 33.9) / 2, 10_000);
    expect(rx).toBeCloseTo(ry);
    expect(radii(32, 200).ry).toBeGreaterThan(40);
  });
});

describe("outlines", () => {
  it("name their origin and hold only path data", () => {
    expect(basemap.origin).toContain("Natural Earth");
    for (const path of [basemap.land, basemap.lakes, basemap.rivers]) {
      expect(path).toMatch(/^M[\dMlz -]+$/);
    }
  });
});
