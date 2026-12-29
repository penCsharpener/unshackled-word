import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import "@/i18n";
import { bibleApi } from "@/lib/bible/api";
import { grammarApi } from "@/lib/grammar/api";
import { StrongsKeyPicker } from "./StrongsKeyPicker";

const entry = (strongs: string, lemma: string) => ({
  strongs,
  lemma,
  transliteration: "",
  gloss: "",
  count: 1,
});
const ENTRIES = [entry("G2316", "θεός"), entry("G2962", "κύριος")];

function Multiple() {
  const [picked, setPicked] = useState<string[]>([]);
  return (
    <>
      <StrongsKeyPicker
        source="public"
        label="Strong"
        value={null}
        picked={picked}
        onChange={(value) => value && setPicked((current) => [...current, value.strongs])}
        onUnpick={(key) => setPicked((current) => current.filter((other) => other !== key))}
      />
      <output>{picked.join(" ")}</output>
    </>
  );
}

afterEach(() => vi.restoreAllMocks());

describe("StrongsKeyPicker with several entries", () => {
  it("stays open after a pick, marks the chosen ones and removes on a second pick", async () => {
    vi.spyOn(grammarApi, "search").mockResolvedValue(ENTRIES as never);
    vi.spyOn(bibleApi, "strongsSummary").mockImplementation(
      async (key) => ENTRIES.find((e) => e.strongs === key) as never,
    );
    const user = userEvent.setup();
    render(
      <QueryClientProvider client={new QueryClient()}>
        <MemoryRouter>
          <Multiple />
        </MemoryRouter>
      </QueryClientProvider>,
    );

    await user.type(screen.getByRole("searchbox", { name: "Strong" }), "o");
    await user.click(await screen.findByRole("option", { name: /θεός/ }));
    await user.click(screen.getByRole("option", { name: /κύριος/ }));

    expect(screen.getByRole("status")).toHaveTextContent("G2316 G2962");
    expect(screen.getByRole("option", { name: /θεός/ })).toHaveAttribute("aria-checked", "true");

    await user.click(screen.getByRole("option", { name: /θεός/ }));
    expect(screen.getByRole("status")).toHaveTextContent(/^G2962$/);
  });
});
