import { describe, expect, it } from "vitest";
import type { GrammarCellForm, GrammarSection } from "./types";
import { applyVariant, sectionVariants } from "./variants";

const form = (strongs: string, occurrences: number, formKey = "קָם"): GrammarCellForm => ({
  code: "Vqp3ms",
  form: formKey,
  formKey,
  spellings: [],
  occurrences,
  corpus: "ot",
  status: "confirmed",
  strongs,
});

const sections: GrammarSection[] = [
  {
    id: "finite",
    titleKey: "section.finite",
    tables: [
      {
        id: "finite.qal",
        titleKeys: ["stem.qal"],
        columns: [
          { key: "perfect", labelKey: "hebrewForm.perfect" },
          { key: "imperative", labelKey: "hebrewForm.imperative" },
        ],
        rows: [
          {
            rowKey: "3ms",
            labelKeys: ["pgn.3ms"],
            cells: [
              { columnKey: "perfect", forms: [form("H6965", 9), form("H6965A", 4)] },
              { columnKey: "imperative", forms: [form("H6965I", 2, "קוּם")] },
            ],
          },
          { rowKey: "3fs", labelKeys: ["pgn.3fs"], cells: [] },
        ],
      },
    ],
  },
];

describe("variants", () => {
  it("lists the distinct Strong's variants sorted", () => {
    expect(sectionVariants(sections)).toEqual(["H6965", "H6965A", "H6965I"]);
  });

  it("merges identical spellings of a cell and sums the counts", () => {
    const [section] = applyVariant(sections, null);
    expect(section?.tables[0]?.rows[0]?.cells[0]?.forms).toHaveLength(1);
    expect(section?.tables[0]?.rows[0]?.cells[0]?.forms[0]?.occurrences).toBe(13);
  });

  it("narrows to one variant and drops empty columns, keeping every row", () => {
    const [section] = applyVariant(sections, "H6965I");
    const table = section?.tables[0];
    expect(table?.columns.map((c) => c.key)).toEqual(["imperative"]);
    expect(table?.rows).toHaveLength(2);
  });

  it("drops tables and sections without forms of the variant", () => {
    expect(applyVariant(sections, "H9999")).toEqual([]);
  });
});
