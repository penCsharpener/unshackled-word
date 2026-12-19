import { describe, expect, it } from "vitest";
import { formId, parseFormId } from "./paradigm";

describe("form id", () => {
  it("round-trips code and form key", () => {
    expect(parseFormId(formId("V-AAP-NSM", "λύσας"))).toEqual({
      code: "V-AAP-NSM",
      formKey: "λύσας",
    });
  });

  it("rejects values that are not code~formKey", () => {
    expect(parseFormId(null)).toBeNull();
    expect(parseFormId("V-AAP-NSM")).toBeNull();
    expect(parseFormId("~λύσας")).toBeNull();
    expect(parseFormId("V-AAP-NSM~")).toBeNull();
  });
});
