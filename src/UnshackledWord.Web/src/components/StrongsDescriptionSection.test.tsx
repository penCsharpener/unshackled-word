import { QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { GetStrongsSummaryResponse } from "@/lib/bible/types";
import { resetAgentChoice } from "@/lib/strongsGerman/agentChoice";
import { profiles, testQueryClient } from "@/test/agentFixtures";
import { fixtureSummary, fixtureSummaryWithTexts } from "@/test/fixtures/strongsStats";
import { StrongsDescriptionSection } from "./StrongsDescriptionSection";

// Every text goes through `CollapsibleText`; counting its renders per text tells which block rendered.
const textRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("./CollapsibleText", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./CollapsibleText")>();
  return {
    ...actual,
    CollapsibleText: (props: Parameters<typeof actual.CollapsibleText>[0]) => {
      textRenders.set(props.text, (textRenders.get(props.text) ?? 0) + 1);
      return actual.CollapsibleText(props);
    },
  };
});

type Handler = (body: unknown) => Response;
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

function stubFetch(handlers: Record<string, Handler> = {}) {
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input).replace(/^\/api/, "");
    const key = `${init?.method ?? "GET"} ${url.split("?")[0]}`;
    const body = typeof init?.body === "string" ? JSON.parse(init.body) : undefined;
    if (key === "GET /maintainer/agent-runs/profiles") return json(profiles);
    return handlers[key]?.(body) ?? new Response("", { status: 404 });
  });
  vi.stubGlobal("fetch", mock);
  return mock;
}

const posts = (mock: ReturnType<typeof stubFetch>, path: string) =>
  mock.mock.calls
    .filter(([url, init]) => String(url).endsWith(path) && init?.method === "POST")
    .map(([, init]) => JSON.parse(String(init?.body)));

function renderSection(summary: GetStrongsSummaryResponse, maintainer: boolean) {
  return render(
    <QueryClientProvider client={testQueryClient()}>
      <StrongsDescriptionSection summary={summary} maintainer={maintainer} />
    </QueryClientProvider>,
  );
}

const block = (kind: string) =>
  screen.getAllByTestId("strongs-text").find((el) => el.dataset.kind === kind) as HTMLElement;

const LEXICON_EN =
  "1) to create, shape, form\n1a) (Qal) to shape, fashion, create (always with God as subject)";
const DEF_EN =
  "(absolutely) to create; (qualified) to cut down (a wood), select, feed (as formative processes)";
const DEF_DE = "(absolut) erschaffen; (eingeschränkt) abholzen (einen Wald), auswählen, nähren";
const KJV_EN = "choose, create (creator), cut down, dispatch, do, make (fat)";

beforeEach(async () => {
  await i18n.changeLanguage("de");
  resetAgentChoice();
  textRenders.clear();
});
afterEach(() => vi.unstubAllGlobals());

describe("StrongsDescriptionSection (roadmap 0036.3)", () => {
  it("approved German alone, with the outdated hint", () => {
    stubFetch();
    renderSection(fixtureSummaryWithTexts, false);
    const derivation = block("derivation");
    expect(within(derivation).getByText("eine Grundwurzel;")).toBeInTheDocument();
    expect(within(derivation).queryByText("a primitive root;")).toBeNull();
    expect(within(derivation).getByText(/veraltet/)).toBeInTheDocument();
  });

  it("no German: English with the badge 'Englisch' and the note on a shortened text", () => {
    stubFetch();
    renderSection(fixtureSummaryWithTexts, false);
    const kjv = block("kjvDef");
    expect(within(kjv).getByText(KJV_EN)).toBeInTheDocument();
    expect(within(kjv).getByText("Englisch")).toBeInTheDocument();
    const lexicon = block("lexicon");
    expect(within(lexicon).getByText("Der englische Text ist gekürzt.")).toBeInTheDocument();
    expect(lexicon.querySelector("p[lang='en']")).toHaveClass("whitespace-pre-line");
  });

  it("a proposal shows English and German, marked as unreviewed AI text (maintainers)", async () => {
    stubFetch();
    renderSection(fixtureSummaryWithTexts, true);
    const def = block("strongsDef");
    expect(within(def).getByText(DEF_EN)).toBeInTheDocument();
    expect(within(def).getByText(DEF_DE)).toBeInTheDocument();
    expect(within(def).getByText("KI-Übersetzung, nicht geprüft")).toBeInTheDocument();
    expect(within(def).getByRole("button", { name: "Übernehmen" })).toBeInTheDocument();
  });

  it("signed out or reader: no controls and no proposal", () => {
    stubFetch();
    renderSection(fixtureSummaryWithTexts, false);
    expect(screen.queryByText(DEF_DE)).toBeNull();
    expect(screen.queryByText("KI-Übersetzung, nicht geprüft")).toBeNull();
    expect(
      screen.queryByRole("button", { name: /übersetzen|Übernehmen|Bearbeiten|Verwerfen/ }),
    ).toBeNull();
    expect(screen.queryByText("KI-Einstellungen für die Übersetzung")).toBeNull();
    expect(screen.getByText(/STEPBible\.org \(Tyndale House\), CC BY 4\.0/)).toBeInTheDocument();
  });

  it("copes with a number with several variants (no lexicon text) and with no text at all", () => {
    stubFetch();
    const { unmount } = renderSection(
      { ...fixtureSummaryWithTexts, lexiconText: undefined },
      false,
    );
    expect(screen.queryByText("Lexikon (STEP)")).toBeNull();
    expect(screen.getByText("Strong-Wörterbuch (Open Scriptures)")).toBeInTheDocument();
    unmount();
    renderSection(fixtureSummary, true);
    expect(screen.queryByTestId("strongs-description")).toBeNull();
  });

  it("collapses a long text behind 'mehr anzeigen'", async () => {
    stubFetch();
    const long = Array.from({ length: 12 }, (_, i) => `${i + 1}) meaning ${i + 1}`).join("\n");
    renderSection(
      { ...fixtureSummaryWithTexts, lexiconText: { key: "H1254A", english: long } },
      false,
    );
    const more = within(block("lexicon")).getByRole("button", { name: "mehr anzeigen" });
    expect(more).toHaveAttribute("aria-expanded", "false");
    expect(block("lexicon").querySelector("p[lang='en']")).toHaveClass("line-clamp-5");
    await userEvent.click(more);
    expect(
      within(block("lexicon")).getByRole("button", { name: "weniger anzeigen" }),
    ).toHaveAttribute("aria-expanded", "true");
  });

  it("translates one text with the remembered profile; the proposal appears under the English", async () => {
    const mock = stubFetch({
      "POST /maintainer/strongs-german/translate": () =>
        json({
          strongs: "H1254",
          runId: 5,
          profile: "ollama-cloud",
          model: "gemma4:31b",
          promptVersion: "strongs-german-v1",
          inputTokens: 100,
          outputTokens: 50,
          costUsd: 0,
          items: [
            {
              key: "H1254A",
              kind: "lexicon",
              outcome: "proposed",
              state: {
                key: "H1254A",
                kind: "lexicon",
                proposed: {
                  text: "1) erschaffen",
                  status: "proposed",
                  source: "ai",
                  outdated: false,
                },
              },
            },
          ],
        }),
    });
    renderSection(fixtureSummaryWithTexts, true);
    const button = within(block("lexicon")).getByRole("button", {
      name: "Ins Deutsche übersetzen (KI)",
    });
    await waitFor(() => expect(button).toBeEnabled());
    await userEvent.click(button);

    expect(await within(block("lexicon")).findByText("1) erschaffen")).toBeInTheDocument();
    expect(within(block("lexicon")).getByText(/to create, shape, form/)).toBeInTheDocument();
    expect(posts(mock, "/strongs-german/translate")).toEqual([
      { strongs: "H1254", kinds: ["lexicon"], profile: "ollama-cloud" },
    ]);
  });

  it("shows a rejected translation with its reason", async () => {
    stubFetch({
      "POST /maintainer/strongs-german/translate": () =>
        json({
          strongs: "H1254",
          runId: 6,
          profile: "ollama-cloud",
          model: "gemma4:31b",
          promptVersion: "strongs-german-v1",
          inputTokens: 1,
          outputTokens: 1,
          costUsd: 0,
          items: [
            { key: "H1254A", kind: "lexicon", outcome: "rejected", reason: "line count differs" },
          ],
        }),
    });
    renderSection(fixtureSummaryWithTexts, true);
    const button = within(block("lexicon")).getByRole("button", {
      name: "Ins Deutsche übersetzen (KI)",
    });
    await waitFor(() => expect(button).toBeEnabled());
    await userEvent.click(button);
    expect(
      await within(block("lexicon")).findByText(
        "Die KI-Antwort wurde verworfen: line count differs",
      ),
    ).toBeInTheDocument();
  });

  it("approving one text re-renders only that block; then only German shows (render count)", async () => {
    const mock = stubFetch({
      "POST /maintainer/strongs-german/approve": () =>
        json({
          key: "H1254",
          kind: "strongsDef",
          approved: { text: DEF_DE, status: "approved", source: "ai", outdated: false },
        }),
    });
    renderSection(fixtureSummaryWithTexts, true);
    // the profile list has loaded (the translate buttons are enabled) before counting
    await waitFor(() =>
      expect(
        within(block("lexicon")).getByRole("button", { name: "Ins Deutsche übersetzen (KI)" }),
      ).toBeEnabled(),
    );
    const before = new Map(textRenders);

    await userEvent.click(within(block("strongsDef")).getByRole("button", { name: "Übernehmen" }));
    await waitFor(() => expect(within(block("strongsDef")).queryByText(DEF_EN)).toBeNull());

    expect(within(block("strongsDef")).getByText(DEF_DE)).toBeInTheDocument();
    expect(within(block("strongsDef")).queryByText("KI-Übersetzung, nicht geprüft")).toBeNull();
    expect(posts(mock, "/strongs-german/approve")).toEqual([{ key: "H1254", kind: "strongsDef" }]);
    expect(textRenders.get(KJV_EN)).toBe(before.get(KJV_EN));
    expect(textRenders.get(LEXICON_EN)).toBe(before.get(LEXICON_EN));
    expect(textRenders.get("eine Grundwurzel;")).toBe(before.get("eine Grundwurzel;"));
  });

  it("editing saves a human text and re-renders only that block (render count)", async () => {
    const mock = stubFetch({
      "POST /maintainer/strongs-german/edit": (body) =>
        json({
          key: "H1254",
          kind: "strongsDef",
          approved: {
            text: (body as { text: string }).text,
            status: "approved",
            source: "human",
            outdated: false,
          },
        }),
    });
    renderSection(fixtureSummaryWithTexts, true);
    // the profile list has loaded (the translate buttons are enabled) before counting
    await waitFor(() =>
      expect(
        within(block("lexicon")).getByRole("button", { name: "Ins Deutsche übersetzen (KI)" }),
      ).toBeEnabled(),
    );
    const before = new Map(textRenders);

    const def = block("strongsDef");
    await userEvent.click(within(def).getByRole("button", { name: "Bearbeiten" }));
    const field = within(block("strongsDef")).getByRole("textbox", { name: "Deutscher Text" });
    await userEvent.clear(field);
    await userEvent.type(field, "erschaffen");
    await userEvent.click(within(block("strongsDef")).getByRole("button", { name: "Speichern" }));

    expect(await within(block("strongsDef")).findByText("erschaffen")).toBeInTheDocument();
    expect(within(block("strongsDef")).queryByText(DEF_EN)).toBeNull();
    expect(posts(mock, "/strongs-german/edit")).toEqual([
      { key: "H1254", kind: "strongsDef", text: "erschaffen" },
    ]);
    expect(textRenders.get(KJV_EN)).toBe(before.get(KJV_EN));
    expect(textRenders.get(LEXICON_EN)).toBe(before.get(LEXICON_EN));
  });

  it("discarding a proposal leaves the English with the translate button", async () => {
    stubFetch({
      "POST /maintainer/strongs-german/reject": () => json({ key: "H1254", kind: "strongsDef" }),
    });
    renderSection(fixtureSummaryWithTexts, true);
    await userEvent.click(within(block("strongsDef")).getByRole("button", { name: "Verwerfen" }));
    expect(
      await within(block("strongsDef")).findByRole("button", {
        name: "Ins Deutsche übersetzen (KI)",
      }),
    ).toBeInTheDocument();
    expect(within(block("strongsDef")).queryByText(DEF_DE)).toBeNull();
    expect(within(block("strongsDef")).getByText(DEF_EN)).toBeInTheDocument();
  });

  it("a pending proposal is shown beside the approved text", () => {
    stubFetch();
    renderSection(
      {
        ...fixtureSummaryWithTexts,
        lexiconText: {
          key: "H1254A",
          english: "to create",
          german: "erschaffen",
          germanStatus: "approved",
          germanSource: "ai",
          proposalPending: true,
          proposedGerman: "schaffen",
        },
      },
      true,
    );
    const lexicon = block("lexicon");
    expect(within(lexicon).getByText("Geprüfter Text")).toBeInTheDocument();
    expect(within(lexicon).getByText("erschaffen")).toBeInTheDocument();
    expect(within(lexicon).getByText("schaffen")).toBeInTheDocument();
    expect(within(lexicon).getByText("to create")).toBeInTheDocument();
  });
});
