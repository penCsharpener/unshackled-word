import { describe, expect, it } from "vitest";
import type { Me } from "@/lib/auth/api";
import { chapterLxxQuery, nextSidePanelMode, sidePanelModes } from "./sidePanel";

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
    expect(sidePanelModes(false)).toEqual([
      "tsk",
      "original",
      "syntax",
      "similar",
      "places",
      "off",
    ]);
    expect(nextSidePanelMode("syntax", false)).toBe("similar");
  });

  it("skips Satzbau where no MACULA data exists", () => {
    expect(sidePanelModes(true, false)).toEqual([
      "tsk",
      "original",
      "lxx",
      "similar",
      "places",
      "off",
    ]);
    expect(nextSidePanelMode("original", true, false)).toBe("lxx");
  });
});

describe("cache of the Septuagint chapter (0043.5f)", () => {
  const user = (role: string) => ({ roles: [role] }) as unknown as Me;
  const keyOf = (role?: string) =>
    chapterLxxQuery(1, 1, {
      status: role ? "authenticated" : "anonymous",
      user: role ? user(role) : null,
    }).queryKey;

  it("keeps the answer for Admin/Maintainer apart from that of everyone else", () => {
    expect(keyOf("User")).toEqual(keyOf());
    expect(keyOf("Maintainer")).toEqual(keyOf("Admin"));
    expect(keyOf("Maintainer")).not.toEqual(keyOf());
  });

  it("asks only when the role is known", () => {
    expect(chapterLxxQuery(1, 1, { status: "loading", user: null }).enabled).toBe(false);
    expect(chapterLxxQuery(1, 1, { status: "anonymous", user: null }).enabled).toBe(true);
  });
});
