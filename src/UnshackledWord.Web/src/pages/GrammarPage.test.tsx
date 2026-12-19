import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { json, me, stubApi } from "@/test/authHelpers";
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
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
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

  describe("with LXX forms", () => {
    const lxxForm = (code: string, text: string, status: string, corpus = "lxx") => ({
      code,
      form: text,
      formKey: text,
      spellings: [],
      occurrences: 2,
      corpus,
      status,
    });
    const lxxSections = [
      {
        id: "imperative",
        titleKey: "section.imperative",
        tables: [
          {
            id: "imperative.active",
            titleKeys: ["mood.imperative", "voice.active"],
            columns: [{ key: "aorist", labelKey: "tense.aorist" }],
            rows: [
              {
                rowKey: "second.singular",
                labelKeys: ["person.second", "number.singular"],
                cells: [
                  {
                    columnKey: "aorist",
                    forms: [
                      lxxForm("V-AAM-2S", "λῦσον", "confirmed", "nt"),
                      lxxForm("V-AAM-2S", "λῦσον", "confirmed"),
                      lxxForm("V-AAM-2S", "λύσεις", "proposed"),
                    ],
                  },
                ],
              },
            ],
          },
        ],
      },
    ];
    const hit = (status: string) => ({
      lxxWordId: 7,
      lxxVerseId: 8,
      status,
      ref: "Gen.1:1",
      textForm: "default",
      bibleBookId: 1,
      chapter: 1,
      verse: 1,
      subverse: 0,
      words: [{ text: "λύσεις", matched: true }],
    });
    const stub = (roles: string[] | null) =>
      stubApi({
        "GET /auth/me": () => (roles ? json({ ...me, roles }) : new Response("", { status: 401 })),
        [`GET /grammar/lemmas/${encoded}`]: () =>
          json({
            group: { ...group, countLxxConfirmed: 2, countLxxProposed: 2 },
            sections: lxxSections,
          }),
        [`GET /grammar/lemmas/${encoded}/rows`]: () => json({ rows: [] }),
        [`GET /grammar/lemmas/${encoded}/occurrences?code=V-AAM-2S&formKey=%CE%BB%CF%8D%CF%83%CE%B5%CE%B9%CF%82&page=1&corpus=lxx&status=proposed`]:
          () =>
            json({
              strongs: "G3089",
              language: "greek",
              page: 1,
              pageSize: 30,
              totalItems: 1,
              totalPages: 1,
              items: [],
              corpus: "lxx",
              lxxItems: [hit("proposed")],
            }),
      });

    it("merges confirmed NT and LXX, keeps proposed apart and filters by corpus", async () => {
      stub(null);
      const user = userEvent.setup();
      renderGrammar(`/grammar/${encoded}`);
      const merged = await screen.findByText("λῦσον");
      expect(merged.closest("[data-form-id]")?.textContent).toContain("4");
      expect(screen.getByText("λύσεις")).toHaveClass("italic");
      expect(screen.queryByRole("switch", { name: "nur vorgeschlagene" })).not.toBeInTheDocument();

      await user.click(screen.getByRole("button", { name: "NT" }));
      expect(screen.queryByText("λύσεις")).not.toBeInTheDocument();
      await user.click(screen.getByRole("button", { name: "LXX" }));
      expect(screen.getByText("λύσεις")).toBeInTheDocument();
    });

    it("lets a maintainer filter proposed forms and open the LXX review from a hit", async () => {
      stub(["Maintainer"]);
      const user = userEvent.setup();
      renderGrammar(`/grammar/${encoded}`);
      await user.click(await screen.findByRole("switch", { name: "nur vorgeschlagene" }));
      expect(screen.queryByText("λῦσον")).not.toBeInTheDocument();
      await user.click(screen.getByText("λύσεις"));
      const link = await screen.findByRole("link", { name: "Gen.1:1 in der LXX-Prüfung öffnen" });
      expect(link).toHaveAttribute("href", "/edit/lxx/1/1");
    });
  });
});
