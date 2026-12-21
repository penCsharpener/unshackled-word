import { describe, expect, it } from "vitest";
import { nextSidePanelMode, sidePanelModes } from "./sidePanel";

describe("side panel mode under the verses", () => {
  it("cycles TSK → original → syntax → LXX → similar → off → TSK without a notes step", () => {
    expect(nextSidePanelMode("tsk")).toBe("original");
    expect(nextSidePanelMode("original")).toBe("syntax");
    expect(nextSidePanelMode("syntax")).toBe("lxx");
    expect(nextSidePanelMode("lxx")).toBe("similar");
    expect(nextSidePanelMode("similar")).toBe("off");
    expect(nextSidePanelMode("off")).toBe("tsk");
  });

  it("skips the LXX in New Testament chapters", () => {
    expect(sidePanelModes(false)).toEqual(["tsk", "original", "syntax", "similar", "off"]);
    expect(nextSidePanelMode("syntax", false)).toBe("similar");
  });

  it("skips Satzbau where no MACULA data exists", () => {
    expect(sidePanelModes(true, false)).toEqual(["tsk", "original", "lxx", "similar", "off"]);
    expect(nextSidePanelMode("original", true, false)).toBe("lxx");
  });
});
