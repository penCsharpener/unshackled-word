import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import type { AgentExampleResponse } from "@/lib/agent/types";
import { json, stubApi } from "@/test/authHelpers";
import { AgentExampleSection } from "./AgentExampleSection";

const renders = vi.hoisted(() => ({ badge: 0, buttons: {} as Record<string, number> }));
vi.mock("@/components/StatusBadge", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/StatusBadge")>();
  return {
    ...actual,
    StatusBadge: (props: Parameters<typeof actual.StatusBadge>[0]) => {
      renders.badge++;
      return actual.StatusBadge(props);
    },
  };
});
vi.mock("@/components/Button", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/components/Button")>();
  return {
    ...actual,
    Button: (props: Parameters<typeof actual.Button>[0]) => {
      const key = props["aria-label"];
      if (key) renders.buttons[key] = (renders.buttons[key] ?? 0) + 1;
      return actual.Button(props);
    },
  };
});

const response: AgentExampleResponse = {
  mode: "redo",
  ref: "Mk 1:6",
  promptVersion: "greek-v2",
  packageJson: '{"packageId":"p_example3","verses":[]}',
  answerJson: '{"packageId":"p_example3","verses":[{"v":"v1"}]}',
  markdown: "## Example 3: Mk 1:6\n\nPackage:\n",
  warnings: ["g3: no link in the proposal; the unmapped reason is a TODO."],
};

const URL_KEY =
  "GET /maintainer/agent/example/verse?ref=Mk+1%3A6&mode=fill-open&promptVersion=greek-v1&number=3&confirmed=true";

let writeText: ReturnType<typeof vi.fn>;
beforeEach(() => {
  i18n.changeLanguage("en");
  renders.badge = 0;
  renders.buttons = {};
  writeText = vi.fn(async () => {});
  vi.stubGlobal("navigator", { ...navigator, clipboard: { writeText } });
});
afterEach(() => {
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

function renderSection() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <AgentExampleSection />
    </QueryClientProvider>,
  );
}

async function fillAndSubmit() {
  await userEvent.type(screen.getByLabelText("Verse"), "Mk 1:6");
  await userEvent.selectOptions(screen.getByLabelText("Prompt version:"), "greek-v1");
  await userEvent.selectOptions(screen.getByLabelText("Mode:"), "fill-open");
  await userEvent.type(screen.getByLabelText("Example number"), "3");
  await userEvent.click(screen.getByRole("switch"));
  await userEvent.click(screen.getByRole("button", { name: "Generate" }));
}

describe("AgentExampleSection", () => {
  it("shows the empty state before the first submit and no request", () => {
    const fetchMock = stubApi({});
    renderSection();
    expect(screen.getByText("Enter a verse and press Generate.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Generate" })).toBeDisabled();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("sends the form as query, shows the loading state, then note, warnings and three blocks", async () => {
    let release: (value: Response) => void = () => {};
    const fetchMock = vi.fn(
      (_url: string) =>
        new Promise<Response>((resolve) => {
          release = resolve;
        }),
    );
    vi.stubGlobal("fetch", fetchMock);
    renderSection();
    await fillAndSubmit();
    expect(await screen.findByRole("button", { name: "Generating …" })).toBeDisabled();
    expect(fetchMock.mock.calls[0]?.[0]).toBe(`/api${URL_KEY.slice(4)}`);
    release(json(response));

    expect(await screen.findByText(/shows the verse as the AI would see it/)).toBeInTheDocument();
    expect(screen.getByText(/g3: no link in the proposal/)).toBeInTheDocument();
    expect(screen.getByLabelText("Package").textContent).toBe(response.packageJson);
    expect(screen.getByLabelText("Answer").textContent).toBe(response.answerJson);
    expect(screen.getByLabelText("Markdown").textContent).toBe(response.markdown);
    expect(screen.queryByText("Enter a verse and press Generate.")).toBeNull();
  });

  it("shows the server text of a 409", async () => {
    stubApi({
      [URL_KEY]: () =>
        json({ errors: { generalErrors: ["Mk 1:6 has no confirmed mapping yet"] } }, 409),
    });
    renderSection();
    await fillAndSubmit();
    expect(await screen.findByRole("alert")).toHaveTextContent("has no confirmed mapping yet");
  });

  it("copies the text of a block and resets the label after 2 seconds", async () => {
    stubApi({ [URL_KEY]: () => json(response) });
    renderSection();
    await fillAndSubmit();
    const copy = await screen.findByRole("button", { name: "Copy: Answer" });
    vi.useFakeTimers({ shouldAdvanceTime: true });
    await userEvent.click(copy);
    expect(writeText).toHaveBeenCalledWith(response.answerJson);
    expect(copy).toHaveTextContent("Copied");
    await vi.advanceTimersByTimeAsync(2100);
    await waitFor(() => expect(copy).toHaveTextContent("Copy"));
    expect(copy).not.toHaveTextContent("Copied");
  });

  it("shows a failure message when the clipboard is refused", async () => {
    writeText.mockRejectedValue(new Error("denied"));
    stubApi({ [URL_KEY]: () => json(response) });
    renderSection();
    await fillAndSubmit();
    await userEvent.click(await screen.findByRole("button", { name: "Copy: Package" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Copy failed");
  });

  it("typing in the form does not re-render the result, copying re-renders only that block (render count)", async () => {
    stubApi({ [URL_KEY]: () => json(response) });
    renderSection();
    await fillAndSubmit();
    await screen.findByLabelText("Package");

    const badges = renders.badge;
    const buttons = { ...renders.buttons };
    await userEvent.type(screen.getByLabelText("Verse"), "xyz");
    expect(renders.badge).toBe(badges);
    expect(renders.buttons).toEqual(buttons);

    await userEvent.click(screen.getByRole("button", { name: "Copy: Markdown" }));
    await screen.findByText("Copied");
    expect(renders.buttons["Copy: Markdown"]).toBeGreaterThan(buttons["Copy: Markdown"] ?? 0);
    expect(renders.buttons["Copy: Package"]).toBe(buttons["Copy: Package"]);
    expect(renders.buttons["Copy: Answer"]).toBe(buttons["Copy: Answer"]);
    expect(renders.badge).toBe(badges);
  });
});
