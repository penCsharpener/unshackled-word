import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import "@/i18n";
import { ParadigmTable, type ParadigmTableRow } from "./ParadigmTable";
import { alignParadigmRows, ParadigmTableGroup } from "./ParadigmTableGroup";

// Selectable chips are Buttons with `data-form-id`; counting Button renders per id tells which chips rendered.
const chipRenders = vi.hoisted(() => new Map<string, number>());
vi.mock("./Button", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./Button")>();
  return {
    ...actual,
    Button: (props: Parameters<typeof actual.Button>[0]) => {
      const id = (props as { "data-form-id"?: string })["data-form-id"];
      if (id) chipRenders.set(id, (chipRenders.get(id) ?? 0) + 1);
      return actual.Button(props);
    },
  };
});

const chip = (id: string, form: string, occurrences = 1) => ({ id, form, occurrences, code: id });
const columns = [
  { key: "present", label: "Präsens" },
  { key: "aorist", label: "Aorist" },
];
const rows: ParadigmTableRow[] = [
  {
    key: "second.singular",
    label: "2. Sg.",
    cells: [
      { columnKey: "present", forms: [chip("a", "λῦε")] },
      { columnKey: "aorist", forms: [chip("b", "λῦσον", 2)] },
    ],
  },
  {
    key: "third.singular",
    label: "3. Sg.",
    cells: [
      { columnKey: "present", forms: [] },
      { columnKey: "aorist", forms: [] },
    ],
  },
  {
    key: "second.plural",
    label: "2. Pl.",
    cells: [
      { columnKey: "present", forms: [] },
      { columnKey: "aorist", forms: [chip("c", "λύσατε", 3)] },
    ],
  },
];

function Selectable({ hideEmpty = false }: { hideEmpty?: boolean }) {
  const [selected, setSelected] = useState<string | null>(null);
  return (
    <ParadigmTable
      caption="Imperativ Aktiv"
      columns={columns}
      rows={rows}
      hideEmptyRows={hideEmpty}
      lang="grc"
      emptyLabel="keine Form"
      selectedFormId={selected}
      onSelectForm={setSelected}
    />
  );
}

const rowLabels = () =>
  [...screen.getByRole("table").querySelectorAll("tbody th")].map((th) => th.textContent);

describe("ParadigmTable", () => {
  it("shows every row with a dash for empty cells, and only the filled rows on request", () => {
    const { rerender } = render(<Selectable />);
    expect(screen.getByRole("table", { name: "Imperativ Aktiv" })).toBeInTheDocument();
    expect(rowLabels()).toEqual(["2. Sg.", "3. Sg.", "2. Pl."]);
    expect(screen.getAllByText("keine Form")).toHaveLength(3);
    expect(screen.getByRole("columnheader", { name: "Aorist" })).toBeInTheDocument();

    rerender(<Selectable hideEmpty />);
    expect(rowLabels()).toEqual(["2. Sg.", "2. Pl."]);
  });

  it("selecting a form re-renders only the old and the new chip (render count)", async () => {
    const user = userEvent.setup();
    render(<Selectable />);
    const first = screen.getByRole("button", { name: /λῦε/ });
    await user.click(first);
    expect(first).toHaveAttribute("aria-pressed", "true");
    const before = new Map(chipRenders);

    const second = screen.getByRole("button", { name: /λύσατε/ });
    await user.click(second);

    expect(second).toHaveAttribute("aria-pressed", "true");
    expect(first).toHaveAttribute("aria-pressed", "false");
    expect(chipRenders.get("a")).toBe((before.get("a") ?? 0) + 1);
    expect(chipRenders.get("c")).toBe((before.get("c") ?? 0) + 1);
    expect(chipRenders.get("b")).toBe(before.get("b"));
  });

  it("renders chips as plain text without onSelect", () => {
    render(
      <ParadigmTable caption="Artikel" columns={columns} rows={rows} emptyLabel="keine Form" />,
    );
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    expect(screen.getByText("λύσατε").closest("[data-form-id]")).toHaveAttribute(
      "title",
      "c · 3 Stellen",
    );
  });
});

describe("alignParadigmRows", () => {
  it("gives rows with the same key the same height for tables on one line only", () => {
    render(
      <ParadigmTableGroup>
        <ParadigmTable caption="A" columns={columns} rows={rows} emptyLabel="–" />
        <ParadigmTable caption="B" columns={columns} rows={rows} emptyLabel="–" />
        <ParadigmTable caption="C" columns={columns} rows={rows} emptyLabel="–" />
      </ParadigmTableGroup>,
    );
    const tables = screen.getAllByRole("table");
    // A and B share a line (top 0), C wraps (top 100); B's "3. Sg." is taller.
    const rect = (top: number, height: number) => ({ top, height }) as DOMRect;
    tables.forEach((table, index) => {
      table.getBoundingClientRect = () => rect(index === 2 ? 100 : 0, 50);
      for (const tr of table.querySelectorAll<HTMLTableRowElement>("tbody tr")) {
        const tall = index === 1 && tr.dataset.rowKey === "third.singular";
        tr.getBoundingClientRect = () =>
          rect(0, tr.style.height ? Number.parseFloat(tr.style.height) : tall ? 40 : 20);
      }
    });
    const box = tables[0]?.closest(".flex") as HTMLElement;

    alignParadigmRows(box);

    const height = (table: number, key: string) =>
      tables[table]?.querySelector<HTMLTableRowElement>(`tr[data-row-key="${key}"]`)?.style.height;
    expect(height(0, "third.singular")).toBe("40px");
    expect(height(1, "third.singular")).toBe("");
    expect(height(0, "second.singular")).toBe("");
    expect(height(2, "third.singular")).toBe("");
  });
});

describe("ParadigmTable add buttons", () => {
  const addRows: ParadigmTableRow[] = [
    {
      key: "first.plural",
      label: "1. Pl.",
      cells: [
        { columnKey: "present", forms: [], addCode: "V-PAI-1P" },
        { columnKey: "aorist", forms: [chip("b", "ἐλύσαμεν")], addCode: "V-AAI-1P" },
      ],
    },
  ];
  const props = { caption: "Indikativ Aktiv", columns, rows: addRows, emptyLabel: "keine Form" };

  it("shows a + only in empty cells with a code, and only when the table can add", async () => {
    const onAddForm = vi.fn();
    const { rerender } = render(
      <ParadigmTable {...props} onAddForm={onAddForm} addLabel={(code) => `ergänzen ${code}`} />,
    );
    expect(screen.getAllByRole("button", { name: /ergänzen/ })).toHaveLength(1);
    await userEvent.click(screen.getByRole("button", { name: "ergänzen V-PAI-1P" }));
    expect(onAddForm).toHaveBeenCalledWith("V-PAI-1P");

    rerender(<ParadigmTable {...props} />);
    expect(screen.queryByRole("button", { name: /ergänzen/ })).not.toBeInTheDocument();
  });
});
