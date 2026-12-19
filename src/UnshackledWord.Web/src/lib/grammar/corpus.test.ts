import { describe, expect, it } from "vitest";
import { corpusFilter, corpusStats, parseCorpus } from "./corpus";
import type { GrammarCellForm, GrammarSection } from "./types";
import { applyVariant } from "./variants";

const form = (
  corpus: GrammarCellForm["corpus"],
  status: GrammarCellForm["status"],
  occurrences: number,
  formKey = "λυσας",
  code = "V-AAP-NSM",
): GrammarCellForm => ({
  code,
  form: formKey,
  formKey,
  spellings: [],
  occurrences,
  corpus,
  status,
});

const section = (forms: GrammarCellForm[], other: GrammarCellForm[] = []): GrammarSection[] => [
  {
    id: "finite",
    titleKey: "section.finite",
    tables: [
      {
        id: "t",
        titleKeys: [],
        columns: [
          { key: "a", labelKey: "x" },
          { key: "b", labelKey: "y" },
        ],
        rows: [
          {
            rowKey: "r",
            labelKeys: [],
            cells: [
              { columnKey: "a", forms },
              { columnKey: "b", forms: other },
            ],
          },
        ],
      },
    ],
  },
];

const tableOf = (sections: GrammarSection[]) => sections[0]?.tables[0];
const cellForms = (sections: GrammarSection[]) => tableOf(sections)?.rows[0]?.cells[0]?.forms ?? [];

describe("corpus switch", () => {
  it("parses the param", () => {
    expect(parseCorpus("lxx")).toBe("lxx");
    expect(parseCorpus("x")).toBe("both");
    expect(parseCorpus(null)).toBe("both");
  });

  it("reports LXX and proposed forms", () => {
    expect(corpusStats(section([form("nt", "confirmed", 1)]))).toEqual({
      lxx: false,
      proposed: false,
      added: false,
      gloss: false,
    });
    expect(corpusStats(section([form("lxx", "proposed", 1)]))).toEqual({
      lxx: true,
      proposed: true,
      added: false,
      gloss: false,
    });
  });

  it("merges confirmed NT and LXX of one spelling, keeps proposed apart", () => {
    const sections = section([
      form("nt", "confirmed", 3),
      form("lxx", "confirmed", 4),
      form("lxx", "proposed", 2),
    ]);
    const forms = cellForms(applyVariant(sections, null, corpusFilter("both", false)));
    expect(forms).toHaveLength(2);
    expect(forms[0]).toMatchObject({ occurrences: 7, corpus: "both", status: "confirmed" });
    expect(forms[1]).toMatchObject({ occurrences: 2, corpus: "lxx", status: "proposed" });
  });

  it("filters by corpus and drops empty columns, tables and sections", () => {
    const sections = section([form("nt", "confirmed", 3)], [form("lxx", "confirmed", 1, "λυσον")]);
    const lxx = applyVariant(sections, null, corpusFilter("lxx", false));
    expect(tableOf(lxx)?.columns.map((c) => c.key)).toEqual(["b"]);
    expect(tableOf(applyVariant(sections, null, corpusFilter("nt", false)))?.columns).toHaveLength(
      1,
    );
    expect(
      applyVariant(section([form("nt", "confirmed", 1)]), null, corpusFilter("lxx", false)),
    ).toEqual([]);
  });

  it("only proposed keeps proposed forms", () => {
    const sections = section([form("lxx", "confirmed", 3), form("lxx", "proposed", 1, "λυσον")]);
    const forms = cellForms(applyVariant(sections, null, corpusFilter("both", true)));
    expect(forms.map((f) => f.formKey)).toEqual(["λυσον"]);
  });
});
