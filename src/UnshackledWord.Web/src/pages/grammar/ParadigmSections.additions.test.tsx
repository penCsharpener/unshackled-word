import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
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
const lemmaBody = (added: boolean) => ({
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
                : added
                  ? [form("V-PAI-1P", "λύομεν", "added")]
                  : [];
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
const addition = {
  id: 10,
  lemmaKey: KEY,
  strongs: "G3089",
  code: "V-PAI-1P",
  form: "λύομεν",
  formKey: "λύομεν",
  source: "Standardparadigma",
  updatedAt: "2026-12-19T10:00:00Z",
};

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

const bodiesOf = (fetchMock: ReturnType<typeof stubApi>, method: string) =>
  fetchMock.mock.calls
    .filter(([, init]) => init?.method === method)
    .map(([, init]) => JSON.parse(String(init?.body)));

describe("added forms on the Grammatik page", () => {
  it("shows an added form to everyone as `ergänzt` without a count, and a switch hides it", async () => {
    stubApi({
      "GET /auth/me": () => new Response("", { status: 401 }),
      [`GET /grammar/lemmas/${encoded}`]: () => json(lemmaBody(true)),
      [`GET /grammar/lemmas/${encoded}/rows`]: () => json({ rows: [] }),
    });
    const user = userEvent.setup();
    renderGrammar();

    const chip = (await screen.findByText("λύομεν")).closest("[data-form-id]");
    expect(chip).toHaveTextContent("ergänzt");
    expect(chip?.querySelector("sup")).toBeNull();
    expect(screen.queryByRole("button", { name: /Form ergänzen/ })).not.toBeInTheDocument();

    await user.click(screen.getByRole("switch", { name: "ergänzte Formen" }));
    expect(screen.queryByText("λύομεν")).not.toBeInTheDocument();
    expect(localStorage.getItem("uw.grammar.showAdded")).toBe("false");
  });

  describe("as a maintainer", () => {
    let added = false;
    const stub = (post?: () => Response) =>
      stubApi({
        "GET /auth/me": () => json({ ...me, roles: ["Maintainer"] }),
        [`GET /grammar/lemmas/${encoded}`]: () => json(lemmaBody(added)),
        [`GET /grammar/lemmas/${encoded}/rows`]: () => json({ rows: [] }),
        [`GET /maintainer/grammar-forms/additions?${new URLSearchParams({ lemmaKey: KEY })}`]: () =>
          json({ additions: added ? [addition] : [] }),
        "POST /maintainer/grammar-forms/additions":
          post ??
          (() => {
            added = true;
            return json({ addition, lemma: lemmaBody(true) });
          }),
        "PUT /maintainer/grammar-forms/additions/10": () =>
          json({ addition: { ...addition, form: "λύομέν" }, lemma: lemmaBody(true) }),
        "DELETE /maintainer/grammar-forms/additions/10": () => {
          added = false;
          return json({ addition, lemma: lemmaBody(false) });
        },
      });

    it("adds a form through the + of an empty cell", async () => {
      added = false;
      const fetchMock = stub();
      const user = userEvent.setup();
      renderGrammar();

      await user.click(await screen.findByRole("button", { name: "Form ergänzen: V-PAI-1P" }));
      const dialog = await screen.findByRole("dialog");
      expect(within(dialog).getByRole("textbox", { name: "Code" })).toHaveValue("V-PAI-1P");
      expect(within(dialog).getByText("Präsens Indikativ Aktiv, 1. Pl.")).toBeInTheDocument();
      await user.type(within(dialog).getByRole("textbox", { name: "Form" }), "λύομεν");
      await user.click(within(dialog).getByRole("button", { name: "Speichern" }));

      const chip = (await screen.findByText("λύομεν")).closest("[data-form-id]");
      expect(chip).toHaveTextContent("ergänzt");
      expect(bodiesOf(fetchMock, "POST")).toEqual([
        { lemmaKey: KEY, strongs: "G3089", code: "V-PAI-1P", form: "λύομεν" },
      ]);
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });

    it("shows the server's 409 message inline and keeps the dialog open", async () => {
      added = false;
      stub(
        () =>
          new Response(JSON.stringify({ errors: { generalErrors: ["belegt (2 Stellen)"] } }), {
            status: 409,
          }),
      );
      const user = userEvent.setup();
      renderGrammar();

      await user.click(await screen.findByRole("button", { name: "Form ergänzen: V-PAI-1P" }));
      const dialog = await screen.findByRole("dialog");
      await user.type(within(dialog).getByRole("textbox", { name: "Form" }), "λύομεν");
      await user.click(within(dialog).getByRole("button", { name: "Speichern" }));

      expect(await within(dialog).findByText("belegt (2 Stellen)")).toBeInTheDocument();
    });

    it("refuses Latin letters before asking the server", async () => {
      added = false;
      const fetchMock = stub();
      const user = userEvent.setup();
      renderGrammar();

      await user.click(await screen.findByRole("button", { name: "Form ergänzen: V-PAI-1P" }));
      const dialog = await screen.findByRole("dialog");
      await user.type(within(dialog).getByRole("textbox", { name: "Form" }), "lyomen");
      await user.click(within(dialog).getByRole("button", { name: "Speichern" }));

      expect(within(dialog).getByRole("alert")).toHaveTextContent("Nur griechische Buchstaben");
      expect(bodiesOf(fetchMock, "POST")).toEqual([]);
    });

    it("builds the code of '+ Form ergänzen' from the dropdowns with a live label", async () => {
      added = false;
      const fetchMock = stub();
      const user = userEvent.setup();
      renderGrammar();

      await user.click(await screen.findByRole("button", { name: "+ Form ergänzen" }));
      const dialog = await screen.findByRole("dialog");
      const code = within(dialog).getByRole("textbox", { name: "Code" });
      expect(code).not.toHaveAttribute("readonly");
      await user.selectOptions(within(dialog).getByRole("combobox", { name: "Tempus:" }), "Aorist");
      await user.selectOptions(
        within(dialog).getByRole("combobox", { name: "Genus verbi:" }),
        "Aktiv",
      );
      await user.selectOptions(
        within(dialog).getByRole("combobox", { name: "Modus:" }),
        "Indikativ",
      );
      await user.selectOptions(
        within(dialog).getByRole("combobox", { name: "Person:" }),
        "3. Person",
      );
      await user.selectOptions(
        within(dialog).getByRole("combobox", { name: "Numerus:" }),
        "Plural",
      );
      expect(code).toHaveValue("V-AAI-3P");
      expect(within(dialog).getByText("Aorist Indikativ Aktiv, 3. Pl.")).toBeInTheDocument();
      await user.type(within(dialog).getByRole("textbox", { name: "Form" }), "ἔλυσαν");
      await user.click(within(dialog).getByRole("button", { name: "Speichern" }));
      await screen.findByText("λύομεν");
      expect(bodiesOf(fetchMock, "POST")[0]).toMatchObject({ code: "V-AAI-3P", form: "ἔλυσαν" });
    });

    it("edits an added form from its panel", async () => {
      added = true;
      const fetchMock = stub();
      const user = userEvent.setup();
      renderGrammar();

      await user.click(await screen.findByText("λύομεν"));
      expect(await screen.findByText(/Quelle: Standardparadigma/)).toBeInTheDocument();
      await user.click(await screen.findByRole("button", { name: "Bearbeiten" }));
      const dialog = await screen.findByRole("dialog");
      const field = within(dialog).getByRole("textbox", { name: "Form" });
      expect(field).toHaveValue("λύομεν");
      await user.clear(field);
      await user.type(field, "λύομέν");
      await user.click(within(dialog).getByRole("button", { name: "Speichern" }));

      await vi.waitFor(() => expect(bodiesOf(fetchMock, "PUT")).toHaveLength(1));
      expect(bodiesOf(fetchMock, "PUT")[0]).toMatchObject({ code: "V-PAI-1P", form: "λύομέν" });
    });

    it("removes an added form after a confirm and the cell is empty again", async () => {
      added = true;
      stub();
      const user = userEvent.setup();
      renderGrammar();

      await user.click(await screen.findByText("λύομεν"));
      await user.click(await screen.findByRole("button", { name: "Entfernen" }));
      const confirm = await screen.findByRole("dialog", { name: "Ergänzte Form entfernen" });
      expect(within(confirm).getByText("„λύομεν“ entfernen?")).toBeInTheDocument();
      await user.click(within(confirm).getByRole("button", { name: "Entfernen" }));

      expect(
        await screen.findByRole("button", { name: "Form ergänzen: V-PAI-1P" }),
      ).toBeInTheDocument();
      expect(screen.queryByText("λύομεν")).not.toBeInTheDocument();
    });
  });
});
