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
});

describe("GrammarPage", () => {
  it("shows the example lemmas on the start page", () => {
    stubApi({});
    renderGrammar("/grammar");
    expect(screen.getByRole("link", { name: "λόγος" })).toHaveAttribute(
      "href",
      `/grammar/${encodeURIComponent("G3056 λόγος")}`,
    );
  });

  it("picks a suggestion with the keyboard and lists the rows of the lemma", async () => {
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
      [`GET /grammar/lemmas/${encoded}`]: () => json({ group, paradigmGroups: [] }),
      [`GET /grammar/lemmas/${encoded}/rows`]: () => json({ rows: [row] }),
    });
    const user = userEvent.setup();
    const router = renderGrammar("/grammar");

    await user.type(screen.getByRole("searchbox"), "luo");
    await screen.findByRole("option");
    await user.keyboard("{ArrowDown}{Enter}");

    expect(await screen.findByText("Datenzeilen (1)")).toBeInTheDocument();
    expect(router.state.location.pathname).toBe(`/grammar/${encoded}`);
    expect(screen.getByRole("cell", { name: "V-PAI-1S" })).toBeInTheDocument();
    expect(screen.getByRole("cell", { name: "Präsens" })).toBeInTheDocument();
  });

  it("shows a not-found hint for an unknown lemma key", async () => {
    stubApi({});
    renderGrammar(`/grammar/${encodeURIComponent("G9999 nix")}`);
    expect(await screen.findByText("Dieses Wort gibt es nicht.")).toBeInTheDocument();
  });
});
