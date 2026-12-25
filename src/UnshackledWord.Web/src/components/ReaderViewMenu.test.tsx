import { act, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { BOOK_GEOMETRY_KEY, BOOK_STAGE_KEY, resetBookSettings } from "@/lib/bible/bookSettings";
import { setReaderView } from "@/lib/bible/readerView";
import { ReaderViewMenu, SETTLE_MS } from "./ReaderViewMenu";

beforeEach(async () => {
  await i18n.changeLanguage("de");
});

afterEach(() => {
  vi.useRealTimers();
  setReaderView("flow");
  resetBookSettings();
  localStorage.clear();
});

const geometry = () => JSON.parse(localStorage.getItem(BOOK_GEOMETRY_KEY) ?? "null");
const stage = () => JSON.parse(localStorage.getItem(BOOK_STAGE_KEY) ?? "null");
const open = () => fireEvent.click(screen.getByRole("button", { name: "Ansicht" }), { detail: 1 });
const lines = () => screen.getByLabelText("Zeilen je Spalte (30–70)");
const width = () => screen.getByLabelText("Spaltenbreite in em (16–44)");
const type = (field: HTMLElement, value: string) => fireEvent.change(field, { target: { value } });
const settle = () => act(() => vi.advanceTimersByTime(SETTLE_MS));

function openBook() {
  setReaderView("book");
  render(
    <MemoryRouter>
      <ReaderViewMenu />
    </MemoryRouter>,
  );
  open();
}

describe("ReaderViewMenu", () => {
  it("offers page settings only in the book view", () => {
    render(
      <MemoryRouter>
        <ReaderViewMenu />
      </MemoryRouter>,
    );
    open();
    expect(screen.getByRole("menu")).toBeInTheDocument();
    expect(screen.queryByLabelText("Zeilen je Spalte (30–70)")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("menuitemradio", { name: "Buch" }));
    open();
    expect(screen.getByRole("dialog", { name: "Ansicht" })).toContainElement(lines());
    expect(screen.getByText("Seitenverhältnis 0,70 (Breite zu Höhe)")).toBeInTheDocument();
  });

  it("takes a typed number over once it settles, not per keystroke", () => {
    vi.useFakeTimers();
    openBook();
    type(lines(), "4");
    type(lines(), "40");
    expect(geometry()).toBeNull();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    settle();
    expect(geometry().linesPerColumn).toBe(40);
  });

  it("refuses a value out of range at the field and keeps the last valid one", () => {
    openBook();
    type(width(), "20.5");
    fireEvent.blur(width());
    expect(geometry().columnWidth).toBe(20.5);
    for (const value of ["15.9", "45", ""]) {
      type(width(), value);
      fireEvent.keyDown(width(), { key: "Enter" });
      expect(screen.getByRole("alert")).toHaveTextContent("Nur 16 bis 44. Es bleibt bei 20,5.");
      expect(width()).toHaveAttribute("aria-invalid", "true");
      expect(geometry().columnWidth).toBe(20.5);
    }
    type(width(), "16");
    fireEvent.blur(width());
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(geometry().columnWidth).toBe(16);
    type(lines(), "40.5");
    fireEvent.blur(lines());
    expect(screen.getByRole("alert")).toHaveTextContent("Nur 30 bis 70");
  });

  it("applies what was typed when the menu closes before the pause is over", () => {
    openBook();
    type(lines(), "45");
    fireEvent.keyDown(document, { key: "Escape" });
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(geometry().linesPerColumn).toBe(45);
  });

  it("sets columns, pages, verse per line and smallest font, and resets", async () => {
    const user = userEvent.setup();
    openBook();
    await user.selectOptions(screen.getByLabelText("Spalten je Seite:"), "1");
    expect(width()).toHaveValue(34);
    await user.selectOptions(screen.getByLabelText("Seiten höchstens:"), "1");
    await user.click(screen.getByRole("switch", { name: "Jeder Vers auf neuer Zeile" }));
    await user.clear(screen.getByLabelText("Kleinste Schrift in px (10–20)"));
    await user.type(screen.getByLabelText("Kleinste Schrift in px (10–20)"), "14{Enter}");
    expect(geometry()).toMatchObject({ columns: 1, columnWidth: 34, versePerLine: true });
    expect(stage()).toEqual({ maxPages: 1, minFont: 14 });
    await user.type(lines(), "9");
    await user.click(screen.getByRole("button", { name: "Zurücksetzen" }));
    expect(geometry()).toBeNull();
    expect(stage()).toBeNull();
    expect(width()).toHaveValue(19);
    expect(lines()).toHaveValue(50);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("is used by keyboard: fields keep their keys, the entries move by arrows", async () => {
    const user = userEvent.setup();
    setReaderView("book");
    render(
      <MemoryRouter>
        <ReaderViewMenu />
      </MemoryRouter>,
    );
    screen.getByRole("button", { name: "Ansicht" }).focus();
    await user.keyboard("{Enter}");
    expect(screen.getByRole("menuitemradio", { name: "Buch" })).toHaveFocus();
    await user.keyboard("{ArrowUp}");
    expect(screen.getByRole("menuitemradio", { name: "Fließtext" })).toHaveFocus();
    await user.tab();
    await user.tab();
    await user.tab();
    await user.tab();
    expect(lines()).toHaveFocus();
    // Home belongs to the field, not to the menu entries
    expect(fireEvent.keyDown(lines(), { key: "Home" })).toBe(true);
    expect(lines()).toHaveFocus();
    await user.keyboard("{Escape}");
    expect(screen.getByRole("button", { name: "Ansicht" })).toHaveFocus();
  });
});
