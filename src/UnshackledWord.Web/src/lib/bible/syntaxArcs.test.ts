import { describe, expect, it } from "vitest";
import { type ArcRect, arcPaths } from "./syntaxArcs";

const options = { width: 400, space: 28 };
const rect = (id: number, left: number, top = 30, width = 40): ArcRect => ({
  id,
  left,
  top,
  width,
});

describe("arcPaths", () => {
  it("draws one arc from the dependent to the head on the same line", () => {
    const paths = arcPaths([rect(1, 0), rect(2, 100)], [{ from: 1, to: 2 }], false, options);
    expect(paths).toHaveLength(1);
    // starts at the centre of the dependent, ends at the centre of the head, both 2px above the word
    expect(paths[0]).toMatchObject({ from: 1, to: 2, kind: "arc" });
    expect(paths[0]?.d).toMatch(/^M20,28 C20,/);
    expect(paths[0]?.d).toMatch(/ 120,28$/);
  });

  it("lifts a longer arc higher, up to the room above the words", () => {
    const lift = (distance: number) => {
      const [path] = arcPaths(
        [rect(1, 0), rect(2, distance)],
        [{ from: 1, to: 2 }],
        false,
        options,
      );
      const y = Number(/C20,([\d.-]+)/.exec(path?.d ?? "")?.[1]);
      return 28 - y;
    };
    expect(lift(100)).toBeGreaterThan(lift(40));
    expect(lift(5000)).toBe(options.space);
  });

  it("draws the same geometry for right-to-left text (physical coordinates)", () => {
    const rects = [rect(1, 300), rect(2, 100)];
    const rtl = arcPaths(rects, [{ from: 1, to: 2 }], true, options);
    expect(rtl[0]?.kind).toBe("arc");
    expect(rtl[0]?.d).toMatch(/^M320,28 /);
    expect(rtl[0]?.d).toMatch(/ 120,28$/);
  });

  it("splits a relation across a line break into two dashed half arcs", () => {
    // head on the next line: out of the dependent towards the line end, into the head from the line start
    const paths = arcPaths(
      [rect(1, 340, 30), rect(2, 20, 90)],
      [{ from: 1, to: 2 }],
      false,
      options,
    );
    expect(paths.map((p) => p.kind)).toEqual(["out", "in"]);
    expect(paths[0]?.d).toMatch(/^M360,28 Q360,.* 400,/);
    expect(paths[1]?.d).toMatch(/^M0,.* Q40,.* 40,88$/);
  });

  it("mirrors the line ends for right-to-left text", () => {
    const paths = arcPaths(
      [rect(1, 20, 30), rect(2, 340, 90)],
      [{ from: 1, to: 2 }],
      true,
      options,
    );
    expect(paths[0]?.d).toMatch(/ 0,[\d.]+$/);
    expect(paths[1]?.d).toMatch(/^M400,/);
  });

  it("sends the half arcs the other way when the head is on an earlier line", () => {
    const paths = arcPaths(
      [rect(1, 20, 90), rect(2, 340, 30)],
      [{ from: 1, to: 2 }],
      false,
      options,
    );
    expect(paths[0]?.d).toMatch(/ 0,[\d.]+$/);
    expect(paths[1]?.d).toMatch(/^M400,/);
  });

  it("skips edges whose head or dependent is not on the line", () => {
    expect(arcPaths([rect(1, 0)], [{ from: 1, to: 9 }], false, options)).toEqual([]);
    expect(arcPaths([rect(1, 0)], [{ from: 9, to: 1 }], false, options)).toEqual([]);
    expect(arcPaths([rect(1, 0)], [{ from: 1, to: 1 }], false, options)).toEqual([]);
  });

  it("treats words a few pixels apart vertically as one line", () => {
    const paths = arcPaths(
      [rect(1, 0, 30), rect(2, 100, 33)],
      [{ from: 1, to: 2 }],
      false,
      options,
    );
    expect(paths.map((p) => p.kind)).toEqual(["arc"]);
  });
});
