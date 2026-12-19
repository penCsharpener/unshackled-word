import { describe, expect, it } from "vitest";
import { buildCode, cellCode, parseCode } from "./additionCode";
import { corpusFilter } from "./corpus";
import type { GrammarCellForm } from "./types";

describe("cellCode", () => {
  it("derives Greek codes from table id, row and column", () => {
    expect(cellCode("finite.indicative.active", "first.plural", "present", false)).toBe("V-PAI-1P");
    // the "je Tempus" view adds the tense to the table id
    expect(cellCode("finite.subjunctive.passive.aorist", "third.singular", "aorist", false)).toBe(
      "V-APS-3S",
    );
    expect(cellCode("imperative.active", "second.plural", "aorist", false)).toBe("V-AAM-2P");
    expect(cellCode("infinitive", "middle", "aorist", false)).toBe("V-AMN");
    expect(cellCode("participle.aorist.passive", "genitive", "plural.feminine", false)).toBe(
      "V-APP-GPF",
    );
  });

  it("derives Hebrew codes and skips tables that are not one verb form", () => {
    expect(cellCode("finite.qal", "3ms", "sequentialImperfect", true)).toBe("Vqw3ms");
    expect(cellCode("finite.hophal", "2ms", "imperative", true)).toBe("VHv2ms");
    expect(cellCode("infinitive.piel", "infinitiveConstruct", "form", true)).toBe("Vpcc");
    expect(cellCode("participle.qal", "participleActive", "ms", true)).toBe("Vqrmsa");
    expect(cellCode("suffixedVerb.qal", "3ms", "perfect", true)).toBeNull();
    expect(cellCode("finite.qal", "3ms", "imperative", true)).toBeNull();
    expect(cellCode("nominal.noun", "nominative", "singular", false)).toBeNull();
  });
});

describe("parseCode and buildCode", () => {
  it("round-trips and rejects impossible codes", () => {
    const parts = parseCode("V-PAP-NSM", false);
    expect(parts).toMatchObject({ mood: "P", case: "N", number: "S", gender: "M" });
    expect(buildCode(parts ?? {}, false)).toBe("V-PAP-NSM");
    expect(parseCode("V-PAM-1S", false)).toBeNull();
    expect(parseCode("N-NSM", false)).toBeNull();
    expect(buildCode({ tense: "P", voice: "A", mood: "I" }, false)).toBeNull();
    expect(parseCode("Vqp3ms", true)).toMatchObject({ stem: "q", form: "p" });
  });
});

describe("corpusFilter with added forms", () => {
  const added = { corpus: "added", status: "confirmed" } as GrammarCellForm;
  const lxx = { corpus: "lxx", status: "confirmed" } as GrammarCellForm;

  it("hides added forms only through their own switch", () => {
    expect(corpusFilter("both", false, true)).toBeUndefined();
    expect(corpusFilter("both", false, false)?.(added)).toBe(false);
    expect(corpusFilter("both", false, false)?.(lxx)).toBe(true);
    // an added form belongs to no corpus: the corpus choice keeps it
    expect(corpusFilter("lxx", false, true)?.(added)).toBe(true);
    expect(corpusFilter("nt", false, true)?.(added)).toBe(true);
  });
});
