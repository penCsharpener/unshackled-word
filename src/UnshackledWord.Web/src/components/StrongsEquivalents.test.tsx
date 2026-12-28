import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import type { GetStrongsEquivalentsResponse } from "@/lib/bible/types";
import { StrongsEquivalents } from "./StrongsEquivalents";

const hesed: GetStrongsEquivalentsResponse = {
  strongs: "H2617",
  language: "hebrew",
  items: [
    { strongs: "G1656", lemma: "ἔλεος", gloss: "mercy", count: 190, verseCount: 180 },
    { strongs: "G1343", lemma: "δικαιοσύνη", gloss: "righteousness", count: 8, verseCount: 8 },
    { strongs: "G5485", lemma: "χάρις", gloss: "grace", count: 1, verseCount: 1 },
    { strongs: "G9998", count: 1, verseCount: 1 },
  ],
  occurrenceCount: 250,
  withoutStrongs: 1,
  withoutResult: 49,
};

function renderSection(answer: GetStrongsEquivalentsResponse, roles?: string[]) {
  const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
    if (String(input).includes("/auth/me")) {
      return roles
        ? new Response(JSON.stringify({ userId: 9, email: "m@b.c", displayName: "Max", roles }))
        : new Response("", { status: 401 });
    }
    return new Response(JSON.stringify(answer));
  });
  vi.stubGlobal("fetch", fetchMock);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const view = render(
    <QueryClientProvider client={client}>
      <AuthProvider>
        <MemoryRouter>
          <StrongsEquivalents strongs={answer.strongs} />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
  const asked = () => fetchMock.mock.calls.filter(([url]) => String(url).includes("Equivalents"));
  return { ...view, fetchMock, asked, client };
}

beforeEach(async () => {
  await i18n.changeLanguage("de");
});
afterEach(() => {
  vi.unstubAllGlobals();
});

describe("StrongsEquivalents", () => {
  it("lists the Greek words with counts and folds the single pairs", async () => {
    const { container, client } = renderSection(hesed, ["maintainer"]);
    const section = await screen.findByRole("region", { name: "In der Septuaginta" });
    const bars = within(section).getAllByRole("list")[0] as HTMLElement;
    expect(within(bars).getAllByRole("listitem")).toHaveLength(2);
    expect(within(bars).getByRole("link", { name: "ἔλεος" })).toHaveAttribute(
      "href",
      "/bible/strongs/G1656",
    );
    expect(within(bars).getByText("190")).toBeInTheDocument();
    const fold = container.querySelector("details");
    expect(fold).not.toHaveAttribute("open");
    expect(fold).toHaveTextContent("2 weitere, je einmal");
    expect(fold).toHaveTextContent("χάρις");
    // without a lexicon entry the number itself is the link
    expect(fold).toHaveTextContent("G9998");
    expect(section).toHaveTextContent("Für 49 von 250 Stellen gibt es keine sichere Zuordnung.");
    expect(section).toHaveTextContent("An 1 Stelle steht das griechische Wort fest");
    expect(section).toHaveTextContent("Zuordnung: MACULA, nicht von uns geprüft");
    expect(client.getQueryData(["bible", "strongsEquivalents", "H2617"])).toBeUndefined();
  });

  it("names the other direction for a Greek number and says nothing about missing places", async () => {
    renderSection(
      {
        strongs: "G1656",
        language: "greek",
        items: [{ strongs: "H2617A", lemma: "חֶ֫סֶד", gloss: "kindness", count: 1, verseCount: 1 }],
      },
      ["admin"],
    );
    const section = await screen.findByRole("region", { name: "Steht im Alten Testament für" });
    expect(section).toHaveTextContent("1 Wort, nur einmal");
    expect(section).toHaveTextContent("חֶ֫סֶד");
    expect(section).not.toHaveTextContent("Stellen");
  });

  it("shows no section without equivalents", async () => {
    const { container, asked } = renderSection({ strongs: "G0001", language: "greek", items: [] }, [
      "maintainer",
    ]);
    await waitFor(() => expect(asked()).toHaveLength(1));
    await waitFor(() => expect(container).toBeEmptyDOMElement());
  });

  it.each([undefined, ["user"], ["reviewer"]])("asks nothing for roles %s", async (roles) => {
    const { container, fetchMock, asked } = renderSection(hesed, roles);
    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(asked()).toHaveLength(0);
    expect(container).toBeEmptyDOMElement();
  });
});
