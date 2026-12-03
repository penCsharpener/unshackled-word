import { describe, expect, it } from "vitest";
import { shortGloss } from "./MappingLinkPopover";

describe("shortGloss", () => {
  it("drops the STEP sense suffix and a leading colon", () => {
    expect(shortGloss(": beginning»first:1_beginning")).toBe("beginning");
    expect(shortGloss("to say")).toBe("to say");
    expect(shortGloss(undefined)).toBe("");
  });
});
