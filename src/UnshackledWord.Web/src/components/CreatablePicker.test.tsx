import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import "@/i18n";
import { Button } from "./Button";
import { CreatablePicker, type PickerCreate, type PickerEntry } from "./CreatablePicker";

const ENTRIES: PickerEntry[] = [
  { id: 1, label: "Bavinck, Herman", trailing: "4 Bücher" },
  { id: 2, label: "Berkhof, Louis" },
];
const search = vi.fn(async (query: string) =>
  ENTRIES.filter((entry) => entry.label.toLowerCase().includes(query.toLowerCase())),
);

const create: PickerCreate = {
  label: (text) => `„${text}“ neu anlegen`,
  render: ({ text, onCreated, onCancel }) => (
    <>
      <Button onClick={() => onCreated({ id: 9, label: text })}>anlegen</Button>
      <Button onClick={onCancel}>abbrechen</Button>
    </>
  ),
};

function Harness(props: { multiple?: boolean; creatable?: boolean; onSubmit?: () => void }) {
  const [picked, setPicked] = useState<PickerEntry[]>([]);
  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        props.onSubmit?.();
      }}
    >
      <CreatablePicker
        label="Autoren"
        searchKey="test"
        search={search}
        multiple={props.multiple ?? true}
        picked={picked}
        onChange={setPicked}
        create={props.creatable === false ? undefined : create}
      />
      <output>{picked.map((entry) => entry.label).join(" | ")}</output>
      <Button type="submit">senden</Button>
    </form>
  );
}

const show = (props: Parameters<typeof Harness>[0] = {}) => {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <Harness {...props} />
    </QueryClientProvider>,
  );
  return userEvent.setup();
};
const field = () => screen.getByLabelText("Autoren", { selector: "input" });
const picked = () => screen.getByRole("status");

describe("CreatablePicker", () => {
  it("picks with the keyboard, without submitting the form", async () => {
    const onSubmit = vi.fn();
    const user = show({ onSubmit });
    await user.type(field(), "berk");
    await screen.findByRole("option", { name: /Berkhof/ });
    await vi.waitFor(() =>
      expect(screen.getByRole("combobox")).toHaveAttribute("aria-activedescendant"),
    );
    await user.keyboard("{Enter}");
    expect(picked()).toHaveTextContent(/^Berkhof, Louis$/);
    expect(field()).toHaveValue("");
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("does not pick on Tab", async () => {
    const user = show();
    await user.click(field());
    await screen.findByRole("option", { name: /Bavinck/ });
    await user.tab();
    expect(picked()).toHaveTextContent(/^$/);
    expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
  });

  it("creates an entry from the last option, reached with the arrow keys", async () => {
    const user = show();
    await user.type(field(), "Owen");
    await screen.findByText("Kein Treffer");
    await user.keyboard("{ArrowUp}{Enter}");
    await user.click(screen.getByRole("button", { name: "anlegen" }));
    expect(picked()).toHaveTextContent(/^Owen$/);
    expect(screen.queryByRole("button", { name: "anlegen" })).not.toBeInTheDocument();
    expect(field()).toHaveFocus();
  });

  it("reorders and removes several entries", async () => {
    const user = show();
    await user.click(field());
    await user.click(await screen.findByRole("option", { name: /Bavinck/ }));
    await user.type(field(), "B");
    await user.click(await screen.findByRole("option", { name: /Berkhof/ }));
    expect(screen.getByRole("button", { name: "Bavinck, Herman nach oben" })).toBeDisabled();

    await user.click(screen.getByRole("button", { name: "Berkhof, Louis nach oben" }));
    expect(picked()).toHaveTextContent("Berkhof, Louis | Bavinck, Herman");
    // the moved entry is first now, so the focus goes to its remove button
    expect(screen.getByRole("button", { name: "Berkhof, Louis entfernen" })).toHaveFocus();

    await user.keyboard("{Enter}");
    expect(picked()).toHaveTextContent(/^Bavinck, Herman$/);
    expect(field()).toHaveFocus();
  });

  it("takes one entry, and offers no new one without `create`", async () => {
    const user = show({ multiple: false, creatable: false });
    await user.click(field());
    await screen.findByRole("option", { name: /Bavinck/ });
    expect(screen.getAllByRole("option")).toHaveLength(2);
    await user.click(screen.getByRole("option", { name: /Berkhof/ }));
    expect(screen.queryByLabelText("Autoren", { selector: "input" })).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Berkhof, Louis ändern" }));
    expect(field()).toHaveFocus();
    expect(picked()).toHaveTextContent(/^$/);
  });
});
