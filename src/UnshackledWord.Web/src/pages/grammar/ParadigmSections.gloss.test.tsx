import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { json, me, stubApi } from "@/test/authHelpers";
import { GrammarPage } from "../GrammarPage";

const KEY = "G3089 λύω";
const encoded = encodeURIComponent(KEY);
const group = {
  lemmaKey: KEY,
  language: "grc",
  baseStrongs: "G3089",
  variants: ["G3089"],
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
const ROWS = ["first.singular", "first.plural"];
const form = (code: string, text: string, corpus = "nt", occurrences = 3) => ({
  code,
  form: text,
  formKey: text,
  spellings: [],
  occurrences: corpus === "added" ? 0 : occurrences,
  corpus,
  status: "confirmed",
});
const lemmaBody = (glossStatus: "confirmed" | "proposed" | null) => ({
  group,
  sections: [
    {
      id: "finite",
      titleKey: "section.finite",
      tables: [
        {
          id: "finite.indicative.active",
          titleKeys: ["mood.indicative", "voice.active"],
          columns: [{ key: "present", labelKey: "tense.present" }],
          rows: ROWS.map((rowKey) => {
            const [person, number] = rowKey.split(".");
            const forms =
              rowKey === "first.singular"
                ? [form("V-PAI-1S", "λύω")]
                : [
                    {
                      ...form("V-PAI-1P", "λύομεν"),
                      ...(glossStatus ? { gloss: "wir lösen", glossStatus } : {}),
                    },
                  ];
            return {
              rowKey,
              labelKeys: [`person.${person}`, `number.${number}`],
              cells: [{ columnKey: "present", forms }],
            };
          }),
        },
      ],
    },
  ],
});

function renderGrammar() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createMemoryRouter([{ path: "/grammar/:lemmaKey?", element: <GrammarPage /> }], {
    initialEntries: [`/grammar/${encoded}`],
  });
  render(
    <QueryClientProvider client={client}>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  );
}

afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
});

describe("German glosses on the Grammatik page (0037.8f)", () => {
  it("shows a confirmed gloss under the form without a KI marker, and the switch Deutsch hides it", async () => {
    stubApi({
      "GET /auth/me": () => new Response("", { status: 401 }),
      [`GET /grammar/lemmas/${encoded}`]: () => json(lemmaBody("confirmed")),
      [`GET /grammar/lemmas/${encoded}/rows`]: () => json({ rows: [] }),
    });
    const user = userEvent.setup();
    renderGrammar();

    const gloss = await screen.findByText("wir lösen");
    expect(gloss.closest("[data-form-id]")).not.toHaveTextContent("KI");

    await user.click(screen.getByRole("switch", { name: "Deutsch" }));
    expect(screen.queryByText("wir lösen")).not.toBeInTheDocument();
    expect(localStorage.getItem("uw.grammar.showGloss")).toBe("false");
    await user.click(screen.getByRole("switch", { name: "Deutsch" }));
    expect(await screen.findByText("wir lösen")).toBeInTheDocument();
  });

  it("marks a proposed gloss with KI for a maintainer", async () => {
    stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["Maintainer"] }),
      [`GET /grammar/lemmas/${encoded}`]: () => json(lemmaBody("proposed")),
      [`GET /grammar/lemmas/${encoded}/rows`]: () => json({ rows: [] }),
      [`GET /maintainer/grammar-forms/additions?${new URLSearchParams({ lemmaKey: KEY })}`]: () =>
        json({ additions: [] }),
    });
    renderGrammar();

    const gloss = await screen.findByText(/wir lösen/);
    expect(gloss).toHaveTextContent("KI");
  });

  it("shows no Deutsch switch when the group has no gloss", async () => {
    stubApi({
      "GET /auth/me": () => new Response("", { status: 401 }),
      [`GET /grammar/lemmas/${encoded}`]: () => json(lemmaBody(null)),
      [`GET /grammar/lemmas/${encoded}/rows`]: () => json({ rows: [] }),
    });
    renderGrammar();

    await screen.findAllByText("λύομεν");
    expect(screen.queryByRole("switch", { name: "Deutsch" })).not.toBeInTheDocument();
  });
});
