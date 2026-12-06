import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { type CompositionDraft, type DraftPart, draftFromSet } from "@/lib/composition/review";
import { proposedEpignosis } from "@/test/fixtures/composition";
import { CompositionEditor, type CompositionEditorProps } from "./CompositionEditor";

// The picker is replaced by a stub that counts its renders per part (its label names the part).
const pickerRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("./StrongsKeyPicker", async () => {
  const { Button } = await import("./Button");
  return {
    StrongsKeyPicker: (props: {
      label: string;
      value: { strongs: string } | null;
      onChange: (value: { strongs: string } | null) => void;
    }) => {
      pickerRenders.set(props.label, (pickerRenders.get(props.label) ?? 0) + 1);
      return props.value ? (
        <span>
          {props.label}: {props.value.strongs}
        </span>
      ) : (
        <Button
          onClick={() => props.onChange({ strongs: "G3140" })}
        >{`pick ${props.label}`}</Button>
      );
    },
  };
});

beforeEach(async () => {
  await i18n.changeLanguage("en");
  pickerRenders.clear();
});

function renderEditor(initial: CompositionDraft, props: Partial<CompositionEditorProps> = {}) {
  const onSave = vi.fn();
  const onCancel = vi.fn();
  const view = render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter>
        <CompositionEditor
          strongs="G1922"
          language="greek"
          initial={initial}
          onSave={onSave}
          onCancel={onCancel}
          {...props}
        />
      </MemoryRouter>
    </QueryClientProvider>,
  );
  return { onSave, onCancel, ...view };
}

describe("CompositionEditor", () => {
  it("shows the rules it can check and does not save an incomplete part", async () => {
    const user = userEvent.setup();
    const { onSave } = renderEditor(draftFromSet(undefined, "greek"));
    await user.click(screen.getByRole("button", { name: "Save as manual data" }));
    const alert = screen.getByRole("alert");
    expect(alert).toHaveTextContent("Not saved.");
    expect(alert).toHaveTextContent('Part 1: choose an entry or give "form only".');
    expect(onSave).not.toHaveBeenCalled();

    await user.click(screen.getByRole("button", { name: "pick Entry (part 1)" }));
    await user.click(screen.getByRole("button", { name: "Save as manual data" }));
    expect(onSave).toHaveBeenCalledWith({
      outcome: "links",
      parts: [{ kind: "stem", key: "G3140", hedged: false }],
    });
  });

  it("shows the server's messages, e.g. a cycle", () => {
    renderEditor(draftFromSet(proposedEpignosis, "greek"), {
      errors: [
        "Cycle: G1922 -> G1108 -> G1922. A component chain must never lead back to the word itself.",
      ],
    });
    expect(screen.getByRole("alert")).toHaveTextContent("Cycle: G1922 -> G1108 -> G1922.");
  });

  it("edits kind, hedge and order and saves the parts in reading order", async () => {
    const user = userEvent.setup();
    const { onSave } = renderEditor(draftFromSet(proposedEpignosis, "greek"));
    const rows = screen.getAllByTestId("composition-part-row");
    expect(rows).toHaveLength(2);
    await user.click(within(rows[1] as HTMLElement).getByRole("switch", { name: "probably" }));
    await user.click(screen.getByRole("button", { name: "Move part 2 up" }));
    await user.click(screen.getByRole("button", { name: "Save as manual data" }));
    // the stem now stands first: the client rule refuses it
    expect(screen.getByRole("alert")).toHaveTextContent("The stem comes last");
    expect(onSave).not.toHaveBeenCalled();

    await user.click(screen.getByRole("button", { name: "Move part 1 down" }));
    await user.click(screen.getByRole("button", { name: "Save as manual data" }));
    expect(onSave).toHaveBeenCalledWith({
      outcome: "links",
      parts: [
        { kind: "prefix", key: "G1909", hedged: false },
        { kind: "stem", key: "G1108", hedged: true },
      ],
    });
  });

  it("removes and adds parts and saves another outcome without parts", async () => {
    const user = userEvent.setup();
    const { onSave } = renderEditor(draftFromSet(proposedEpignosis, "greek"));
    await user.click(screen.getByRole("button", { name: "Remove part 1" }));
    expect(screen.getAllByTestId("composition-part-row")).toHaveLength(1);
    await user.click(screen.getByRole("button", { name: "+ Add part" }));
    expect(screen.getAllByTestId("composition-part-row")).toHaveLength(2);
    await user.selectOptions(screen.getByLabelText("Result:"), "primitive");
    expect(screen.queryByTestId("composition-part-row")).toBeNull();
    expect(screen.getByText(/Saves "Basic word" without parts/)).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Save as manual data" }));
    expect(onSave).toHaveBeenCalledWith({ outcome: "primitive", parts: [] });
  });

  it("offers a form from the prefix table for a Greek prefix", async () => {
    const user = userEvent.setup();
    const { onSave } = renderEditor({
      outcome: "links",
      parts: [{ ...(draftFromSet(proposedEpignosis, "greek").parts[0] as DraftPart), key: null }],
    });
    await user.click(screen.getByRole("button", { name: "form only" }));
    await user.selectOptions(screen.getByLabelText("Prefix from the table (part 1):"), "ἀ-");
    await user.click(screen.getByRole("button", { name: "Save as manual data" }));
    expect(onSave).toHaveBeenCalledWith({
      outcome: "links",
      parts: [{ kind: "prefix", form: "ἀ-", hedged: false }],
    });
  });

  it("re-renders only the edited part row (render count)", async () => {
    const user = userEvent.setup();
    renderEditor(draftFromSet(proposedEpignosis, "greek"));
    const before = new Map(pickerRenders);
    const rows = screen.getAllByTestId("composition-part-row");
    await user.click(within(rows[1] as HTMLElement).getByRole("switch", { name: "probably" }));
    expect(pickerRenders.get("Entry (part 1)")).toBe(before.get("Entry (part 1)"));
    expect(pickerRenders.get("Entry (part 2)")).toBe((before.get("Entry (part 2)") ?? 0) + 1);
  });
});
