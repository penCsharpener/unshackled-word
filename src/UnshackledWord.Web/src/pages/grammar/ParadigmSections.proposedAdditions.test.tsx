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
type State = "proposed" | "confirmed" | "none";
const cellForm = (code: string, text: string, corpus: string, status: string) => ({
  code,
  form: text,
  formKey: text,
  spellings: [],
  occurrences: corpus === "added" ? 0 : 3,
  corpus,
  status,
});
const lemmaBody = (state: State) => ({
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
          rows: ["first.singular", "first.plural"].map((rowKey) => {
            const [person, number] = rowKey.split(".");
            const forms =
              rowKey === "first.singular"
                ? [cellForm("V-PAI-1S", "λύω", "nt", "confirmed")]
                : state === "none"
                  ? []
                  : [cellForm("V-PAI-1P", "λύομεν", "added", state)];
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
const addition = (status: string) => ({
  id: 10,
  lemmaKey: KEY,
  strongs: "G3089",
  code: "V-PAI-1P",
  form: "λύομεν",
  formKey: "λύομεν",
  source: "Standardparadigma der Grammatiken",
  status,
  origin: "ai",
  updatedAt: "2026-12-19T10:00:00Z",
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

const reviewBodies = (fetchMock: ReturnType<typeof stubApi>) =>
  fetchMock.mock.calls
    .filter(([, init]) => init?.method === "PUT")
    .map(([, init]) => JSON.parse(String(init?.body)));

describe("proposed added forms (maintainer)", () => {
  let state: State = "proposed";
  const stub = (review?: () => Response) =>
    stubApi({
      "GET /auth/me": () => json({ ...me, roles: ["Maintainer"] }),
      [`GET /grammar/lemmas/${encoded}`]: () => json(lemmaBody(state)),
      [`GET /grammar/lemmas/${encoded}/rows`]: () => json({ rows: [] }),
      [`GET /maintainer/grammar-forms/additions?${new URLSearchParams({ lemmaKey: KEY })}`]: () =>
        json({ additions: state === "none" ? [] : [addition(state)] }),
      "PUT /maintainer/grammar-forms/additions/review":
        review ??
        (() => {
          state = "confirmed";
          return json({ addition: addition("confirmed"), lemma: lemmaBody("confirmed") });
        }),
    });

  it("shows the proposal grey italic with `ergänzt` and `KI`, and the proposed switch keeps it", async () => {
    state = "proposed";
    stub();
    const user = userEvent.setup();
    renderGrammar();

    const chip = (await screen.findByText("λύομεν")).closest("[data-form-id]");
    expect(chip).toHaveTextContent("ergänzt");
    expect(chip).toHaveTextContent("KI");
    expect(screen.getByText("λύομεν")).toHaveClass("italic");

    await user.click(screen.getByRole("switch", { name: /vorgeschlagene/ }));
    expect(screen.getByText("λύομεν")).toBeInTheDocument();
    expect(document.querySelector('[data-form-id="V-PAI-1S~λύω"]')).toBeNull();
    await user.click(screen.getByRole("switch", { name: "ergänzte Formen" }));
    expect(screen.queryByText("λύομεν")).not.toBeInTheDocument();
  });

  it("confirms the proposal from its panel; the chip loses `KI`", async () => {
    state = "proposed";
    const fetchMock = stub();
    const user = userEvent.setup();
    renderGrammar();

    await user.click(await screen.findByText("λύομεν"));
    expect(await screen.findByText(/KI-Vorschlag, nicht im Bibeltext belegt/)).toBeInTheDocument();
    expect(screen.getByText(/Standardparadigma der Grammatiken/)).toBeInTheDocument();
    await user.click(await screen.findByRole("button", { name: "Übernehmen" }));

    await vi.waitFor(() =>
      expect(reviewBodies(fetchMock)).toEqual([{ id: 10, action: "confirm" }]),
    );
    const chip = (await screen.findByText("λύομεν")).closest("[data-form-id]");
    await vi.waitFor(() => expect(chip).not.toHaveTextContent("KI"));
    expect(chip).toHaveTextContent("ergänzt");
  });

  it("shows the server's 409 message when confirming fails", async () => {
    state = "proposed";
    stub(
      () =>
        new Response(
          JSON.stringify({ errors: { generalErrors: ["inzwischen belegt (2 Stellen)"] } }),
          {
            status: 409,
          },
        ),
    );
    const user = userEvent.setup();
    renderGrammar();

    await user.click(await screen.findByText("λύομεν"));
    await user.click(await screen.findByRole("button", { name: "Übernehmen" }));
    expect(await screen.findByText("inzwischen belegt (2 Stellen)")).toBeInTheDocument();
  });

  it("edits the proposal through the review (saved confirmed)", async () => {
    state = "proposed";
    const fetchMock = stub();
    const user = userEvent.setup();
    renderGrammar();

    await user.click(await screen.findByText("λύομεν"));
    await user.click(await screen.findByRole("button", { name: "Bearbeiten" }));
    const dialog = await screen.findByRole("dialog");
    const field = within(dialog).getByRole("textbox", { name: "Form" });
    await user.clear(field);
    await user.type(field, "λύομέν");
    await user.click(within(dialog).getByRole("button", { name: "Speichern" }));

    await vi.waitFor(() => expect(reviewBodies(fetchMock)).toHaveLength(1));
    expect(reviewBodies(fetchMock)[0]).toMatchObject({
      id: 10,
      action: "edit",
      code: "V-PAI-1P",
      form: "λύομέν",
    });
  });

  it("rejects the proposal after a confirm and the cell is empty again", async () => {
    state = "proposed";
    const fetchMock = stub(() => {
      state = "none";
      return json({ addition: addition("rejected"), lemma: lemmaBody("none") });
    });
    const user = userEvent.setup();
    renderGrammar();

    await user.click(await screen.findByText("λύομεν"));
    await user.click(await screen.findByRole("button", { name: "Verwerfen" }));
    const confirm = await screen.findByRole("dialog", { name: "KI-Vorschlag verwerfen" });
    await user.click(within(confirm).getByRole("button", { name: "Verwerfen" }));

    expect(
      await screen.findByRole("button", { name: "Form ergänzen: V-PAI-1P" }),
    ).toBeInTheDocument();
    expect(reviewBodies(fetchMock)).toEqual([{ id: 10, action: "reject" }]);
    expect(screen.queryByText("λύομεν")).not.toBeInTheDocument();
  });
});
