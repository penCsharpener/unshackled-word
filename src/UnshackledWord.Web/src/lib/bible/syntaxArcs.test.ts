import { afterEach, describe, expect, it } from "vitest";
import {
  type ArcRect,
  arcPaths,
  getSyntaxArcMode,
  resetSyntaxArcMode,
  SYNTAX_ARCS_KEY,
  setSyntaxArcMode,
  visibleArcs,
} from "./syntaxArcs";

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

describe("visibleArcs", () => {
  const paths = [
    { from: 1, to: 2, kind: "arc" },
    { from: 3, to: 2, kind: "arc" },
    { from: 4, to: 5, kind: "arc" },
    { from: 6, to: 1, kind: "out" },
  ];

  it("keeps every arc in mode all, hovered or not", () => {
    expect(visibleArcs(paths, "all", undefined)).toBe(paths);
    expect(visibleArcs(paths, "all", 2)).toBe(paths);
  });

  it("draws nothing in mode hover while no word is hovered", () => {
    expect(visibleArcs(paths, "hover", undefined)).toEqual([]);
  });

  it("draws the arc to the head and the arcs of the dependents of the hovered word", () => {
    // 2 is the head of 1 and 3
    expect(visibleArcs(paths, "hover", 2).map((p) => p.from)).toEqual([1, 3]);
    // 1 has a head (2), a dependent half arc (6) and nothing else
    expect(visibleArcs(paths, "hover", 1).map((p) => p.from)).toEqual([1, 6]);
  });

  it("draws nothing for a hovered word without arcs", () => {
    expect(visibleArcs(paths, "hover", 99)).toEqual([]);
  });
});

describe("syntax arc mode store", () => {
  afterEach(() => {
    localStorage.removeItem(SYNTAX_ARCS_KEY);
    resetSyntaxArcMode();
  });

  it("defaults to all and remembers the choice per browser", () => {
    resetSyntaxArcMode();
    expect(getSyntaxArcMode()).toBe("all");
    setSyntaxArcMode("hover");
    expect(localStorage.getItem(SYNTAX_ARCS_KEY)).toBe("hover");
    resetSyntaxArcMode();
    expect(getSyntaxArcMode()).toBe("hover");
  });

  it("falls back to all for an unknown stored value", () => {
    localStorage.setItem(SYNTAX_ARCS_KEY, "nonsense");
    resetSyntaxArcMode();
    expect(getSyntaxArcMode()).toBe("all");
  });
});
