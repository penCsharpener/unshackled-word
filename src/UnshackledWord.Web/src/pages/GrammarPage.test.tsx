import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { json, stubApi } from "@/test/authHelpers";
import { GrammarPage } from "./GrammarPage";

const KEY = "G3089 λύω";
const group = {
  lemmaKey: KEY,
  language: "grc",
  baseStrongs: "G3089",
  variants: [],
  lemma: "λύω",
  transliteration: "luo",
  gloss: "lösen",
  glossLanguage: "de",
  partOfSpeech: "Verb",
  countNt: 42,
  countOt: 0,
  countLxxConfirmed: 0,
  countLxxProposed: 0,
};
const row = {
  code: "V-PAI-1S",
  strongs: "G3089",
  paradigmGroup: "finite",
  keys: {
    tense: "present",
    voice: "active",
    mood: "indicative",
    person: "first",
    number: "singular",
  },
  form: "λύω",
  formKey: "λυω",
  spellings: ["λύω"],
  occurrences: 3,
  corpus: "nt",
  status: "confirmed",
};
const encoded = encodeURIComponent(KEY);

const form = (code: string, text: string, occurrences = 1) => ({
  code,
  form: text,
  spellings: [],
  occurrences,
  corpus: "nt",
  status: "confirmed",
});
const personRows = (
  keys: string[],
  filled: Record<string, ReturnType<typeof form>>,
  columns: string[],
) =>
  keys.map((rowKey) => {
    const [person, number] = rowKey.split(".");
    return {
      rowKey,
      labelKeys: [`person.${person}`, `number.${number}`],
      cells: columns.map((columnKey) => ({
        columnKey,
        forms: filled[`${rowKey}|${columnKey}`] ? [filled[`${rowKey}|${columnKey}`]] : [],
      })),
    };
  });
const sections = [
  {
    id: "finite",
    titleKey: "section.finite",
    tables: [
      {
        id: "finite.indicative.active",
        titleKeys: ["mood.indicative", "voice.active"],
        columns: [
          { key: "present", labelKey: "tense.present" },
          { key: "aorist", labelKey: "tense.aorist" },
        ],
        rows: personRows(
          [
            "first.singular",
            "second.singular",
            "third.singular",
            "first.plural",
            "second.plural",
            "third.plural",
          ],
          {
            "first.singular|present": form("V-PAI-1S", "λύω", 3),
            "third.singular|aorist": form("V-AAI-3S", "ἔλυσεν", 2),
          },
          ["present", "aorist"],
        ),
      },
    ],
  },
  {
    id: "imperative",
    titleKey: "section.imperative",
    tables: [
      {
        id: "imperative.active",
        titleKeys: ["mood.imperative", "voice.active"],
        columns: [{ key: "aorist", labelKey: "tense.aorist" }],
        rows: personRows(
          ["second.singular", "third.singular", "second.plural", "third.plural"],
          {
            "second.singular|aorist": form("V-AAM-2S", "λῦσον", 2),
            "second.plural|aorist": form("V-AAM-2P", "λύσατε", 3),
          },
          ["aorist"],
        ),
      },
    ],
  },
];

function renderGrammar(route: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter([{ path: "/grammar/:lemmaKey?", element: <GrammarPage /> }], {
    initialEntries: [route],
  });
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  return router;
}

afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
});

const imperativeRows = () =>
  screen.getByRole("table", { name: "Imperativ Aktiv" }).querySelectorAll("tbody tr");

describe("GrammarPage", () => {
  it("shows the example lemmas on the start page", () => {
    stubApi({});
    renderGrammar("/grammar");
    expect(screen.getByRole("link", { name: "λόγος" })).toHaveAttribute(
      "href",
      `/grammar/${encodeURIComponent("G3056 λόγος")}`,
    );
  });

  it("picks a suggestion with the keyboard and shows the paradigm, the data rows behind their switch", async () => {
    stubApi({
      "GET /grammar/lemmas?q=luo&take=12": () =>
        json({
          hits: [
            {
              lemmaKey: KEY,
              language: "grc",
              strongs: "G3089",
              lemma: "λύω",
              transliteration: "luo",
              gloss: "lösen",
              glossLanguage: "de",
              partOfSpeech: "Verb",
              count: 42,
            },
          ],
        }),
      [`GET /grammar/lemmas/${encoded}`]: () =>
        json({ group, paradigmGroups: [{ paradigmGroup: "finite", rows: [row] }], sections }),
      [`GET /grammar/lemmas/${encoded}/rows`]: () => json({ rows: [row] }),
    });
    const user = userEvent.setup();
    const router = renderGrammar("/grammar");

    await user.type(screen.getByRole("searchbox"), "luo");
    await screen.findByRole("option");
    await user.keyboard("{ArrowDown}{Enter}");

    // jsdom has no media queries: the narrow default "je Tempus" applies, one table per tense.
    expect(
      await screen.findByRole("table", { name: "Präsens Indikativ Aktiv" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("table", { name: "Aorist Indikativ Aktiv" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(`/grammar/${encoded}`);
    expect(screen.queryByText("Datenzeilen (1)")).not.toBeInTheDocument();

    await user.click(screen.getByRole("switch", { name: "Datenzeilen zeigen (1)" }));
    expect(await screen.findByText("Datenzeilen (1)")).toBeInTheDocument();
    expect(screen.getByRole("cell", { name: "V-PAI-1S" })).toBeInTheDocument();
    expect(screen.getByRole("cell", { name: "Präsens" })).toBeInTheDocument();
  });

  it("shows every imperative row and drops the empty ones on request; the compact view joins the tenses", async () => {
    stubApi({
      [`GET /grammar/lemmas/${encoded}`]: () =>
        json({ group, paradigmGroups: [{ paradigmGroup: "finite", rows: [row] }], sections }),
    });
    const user = userEvent.setup();
    renderGrammar(`/grammar/${encoded}`);

    await screen.findByRole("table", { name: "Imperativ Aktiv" });
    expect([...imperativeRows()].map((tr) => tr.firstElementChild?.textContent)).toEqual([
      "2. Sg.",
      "3. Sg.",
      "2. Pl.",
      "3. Pl.",
    ]);
    await user.click(screen.getByRole("switch", { name: "leere Zeilen ausblenden" }));
    expect([...imperativeRows()].map((tr) => tr.firstElementChild?.textContent)).toEqual([
      "2. Sg.",
      "2. Pl.",
    ]);
    expect(localStorage.getItem("uw.grammar.hideEmpty")).toBe("true");

    await user.click(screen.getByRole("button", { name: "kompakt" }));
    const compact = screen.getByRole("table", { name: "Indikativ Aktiv" });
    expect(compact.querySelectorAll("thead th")).toHaveLength(2);
    expect(
      screen.queryByRole("table", { name: "Präsens Indikativ Aktiv" }),
    ).not.toBeInTheDocument();
  });

  it("shows a not-found hint for an unknown lemma key", async () => {
    stubApi({});
    renderGrammar(`/grammar/${encodeURIComponent("G9999 nix")}`);
    expect(await screen.findByText("Dieses Wort gibt es nicht.")).toBeInTheDocument();
  });
});
