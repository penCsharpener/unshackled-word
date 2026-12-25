import { describe, expect, it } from "vitest";
import { checkIsbn, isbnMatches } from "./isbn";

describe("checkIsbn", () => {
  it("takes ISBN-13 and ISBN-10 with hyphens, spaces and X", () => {
    expect(checkIsbn("978-3-417-25336-8")).toEqual({ isbn13: "9783417253368" });
    expect(checkIsbn("0 8044 2957 x")).toEqual({ isbn13: "9780804429573" });
  });

  it("tells a wrong check digit from a wrong shape", () => {
    expect(checkIsbn("9783417253361")).toEqual({ error: "checkDigit" });
    expect(checkIsbn("3417253361")).toEqual({ error: "checkDigit" });
    expect(checkIsbn("1234567890123")).toEqual({ error: "format" });
    expect(checkIsbn("12345")).toEqual({ error: "format" });
  });

  it("matches a part of an ISBN or the whole ISBN-10", () => {
    expect(isbnMatches(["9783417253368"], "3417-253")).toBe(true);
    expect(isbnMatches(["9783417253368"], "3417253365")).toBe(true);
    expect(isbnMatches([], "")).toBe(true);
    expect(isbnMatches([], "9")).toBe(false);
  });
});
