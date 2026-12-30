import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import {
  BOOK_EDITION_KEY,
  BOOK_GEOMETRY_KEY,
  BOOK_STAGE_KEY,
  resetBookSettings,
} from "@/lib/bible/bookSettings";
import { setReaderView } from "@/lib/bible/readerView";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { ReaderViewMenu, SETTLE_MS } from "./ReaderViewMenu";

const edition: PrintLayout = {
  id: 7,
  name: "Taschenausgabe",
  firstPage: 1,
  lastPage: 900,
  columnsPerPage: 1,
  linesPerColumn: 42,
  columnWidthEm: 26.5,
  versePerLine: true,
  bookStart: "continuous",
  evenPagesLeft: true,
  openEstimatedPages: false,
  chapterInMargin: false,
  indentParagraphs: false,
  versePerLineChapters: "",
  state: "active",
  isbns: [],
  recordedPages: 0,
  updatedAt: "2026-12-25T10:00:00Z",
};
let editions: PrintLayout[] = [];

beforeEach(async () => {
  await i18n.changeLanguage("de");
  editions = [];
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) =>
      String(input).includes("/auth/me")
        ? new Response("", { status: 401 })
        : new Response(JSON.stringify({ printLayouts: editions })),
    ),
  );
});

/** The settings ask who is signed in: the editions depend on it. */
function menu(chapter?: { id: number; name: string }) {
  return render(
    <QueryClientProvider client={new QueryClient()}>
      <AuthProvider>
        <MemoryRouter>
          <ReaderViewMenu chapter={chapter} />
        </MemoryRouter>
      </AuthProvider>
    </QueryClientProvider>,
  );
}

afterEach(() => {
  vi.useRealTimers();
  setReaderView("flow");
  resetBookSettings();
  localStorage.clear();
  vi.unstubAllGlobals();
});

const geometry = () => JSON.parse(localStorage.getItem(BOOK_GEOMETRY_KEY) ?? "null");
const stage = () => JSON.parse(localStorage.getItem(BOOK_STAGE_KEY) ?? "null");
const open = () => fireEvent.click(screen.getByRole("button", { name: "Ansicht" }), { detail: 1 });
const lines = () => screen.getByLabelText("Zeilen je Spalte (30–70)");
const width = () => screen.getByLabelText("Spaltenbreite in em (16–44)");
const openSettings = () =>
  fireEvent.click(screen.getByRole("button", { name: "Weitere Einstellungen …" }));
const colors = () => screen.getByLabelText("Farben:");
const type = (field: HTMLElement, value: string) => fireEvent.change(field, { target: { value } });
const settle = () => act(() => vi.advanceTimersByTime(SETTLE_MS));

function openBook() {
  setReaderView("book");
  menu();
  open();
  openSettings();
}

describe("ReaderViewMenu", () => {
  it.each(["flow", "book"] as const)(
    "offers the speaker colours in the %s view and stores the choice",
    async (view) => {
      setReaderView(view);
      menu();
      open();
      expect(colors()).toHaveValue("off");
      fireEvent.change(colors(), { target: { value: "all" } });
      expect(localStorage.getItem("uw.reader.speakers")).toBe("all");
      expect(colors()).toHaveValue("all");
      fireEvent.change(colors(), { target: { value: "jesus" } });
      expect(localStorage.getItem("uw.reader.speakers")).toBe("jesus");
    },
  );

  it("keeps the page settings out of the menu and offers them only in the book view", () => {
    menu();
    open();
    expect(screen.queryByLabelText("Seitenaufteilung:")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Weitere Einstellungen …" })).toBeNull();
    fireEvent.click(screen.getByRole("menuitemradio", { name: "Buch" }));
    open();
    expect(screen.getByLabelText("Seitenaufteilung:")).toBeInTheDocument();
    expect(screen.queryByLabelText("Zeilen je Spalte (30–70)")).not.toBeInTheDocument();
    openSettings();
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    expect(screen.getByRole("dialog", { name: "Buchseite einrichten" })).toContainElement(lines());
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

  it("applies what was typed when the settings close before the pause is over", () => {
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

  it("sets chapter numbers in the margin and new lines for the verses of the open chapter", async () => {
    const user = userEvent.setup();
    setReaderView("book");
    menu({ id: 19023, name: "Psalmen 23" });
    open();
    openSettings();
    await user.click(screen.getByRole("switch", { name: "Kapitelzahlen am Rand" }));
    const name = "In Psalmen 23 jeder Vers auf neuer Zeile";
    await user.click(screen.getByRole("switch", { name }));
    expect(screen.getByRole("switch", { name })).toBeChecked();
    expect(geometry()).toMatchObject({ chapterInMargin: true, versePerLineChapters: "19023" });
    await user.click(screen.getByRole("switch", { name }));
    expect(geometry().versePerLineChapters).toBe("");
    // with all verses on new lines there is nothing left to choose
    await user.click(screen.getByRole("switch", { name: "Jeder Vers auf neuer Zeile" }));
    expect(screen.queryByRole("switch", { name })).not.toBeInTheDocument();
  });

  it("is used by keyboard: the entries move by arrows, the settings give the focus back", async () => {
    const user = userEvent.setup();
    setReaderView("book");
    menu();
    const trigger = screen.getByRole("button", { name: "Ansicht" });
    trigger.focus();
    await user.keyboard("{Enter}");
    expect(screen.getByRole("menuitemradio", { name: "Buch" })).toHaveFocus();
    await user.keyboard("{ArrowUp}");
    expect(screen.getByRole("menuitemradio", { name: "Fließtext" })).toHaveFocus();
    screen.getByRole("button", { name: "Weitere Einstellungen …" }).focus();
    await user.keyboard("{Enter}");
    // Home belongs to the field
    lines().focus();
    expect(fireEvent.keyDown(lines(), { key: "Home" })).toBe(true);
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
  });

  it("offers the printed editions, whose page replaces the reader's own settings", async () => {
    editions = [
      edition,
      { ...edition, id: 8, name: "Vorschlag", state: "proposed" },
      { ...edition, id: 9, name: "Abgelehnt", state: "rejected" },
    ];
    localStorage.setItem(BOOK_GEOMETRY_KEY, JSON.stringify({ columns: 2, linesPerColumn: 61 }));
    localStorage.setItem(BOOK_STAGE_KEY, JSON.stringify({ maxPages: 1, minFont: 14 }));
    const user = userEvent.setup();
    setReaderView("book");
    menu();
    open();
    const choice = screen.getByLabelText("Seitenaufteilung:");
    await screen.findByRole("option", { name: "Taschenausgabe" });
    expect([...(choice as HTMLSelectElement).options].map((o) => o.text)).toEqual([
      "Frei",
      "Taschenausgabe",
      "Vorschlag (vorgeschlagen)",
    ]);
    await user.selectOptions(choice, "7");
    expect(localStorage.getItem(BOOK_EDITION_KEY)).toBe("7");
    openSettings();
    expect(screen.getByText(/Die Druckausgabe gibt Spalten/)).toBeInTheDocument();
    expect(lines()).toHaveValue(42);
    expect(width()).toHaveValue(26.5);
    expect(lines()).toBeDisabled();
    expect(width()).toBeDisabled();
    expect(screen.getByLabelText("Spalten je Seite:")).toBeDisabled();
    expect(screen.getByLabelText("Spalten je Seite:")).toHaveValue("1");
    expect(screen.getByRole("switch", { name: "Jeder Vers auf neuer Zeile" })).toBeDisabled();
    // what belongs to the window stays the reader's
    expect(screen.getByLabelText("Seiten höchstens:")).toBeEnabled();
    expect(screen.getByLabelText("Kleinste Schrift in px (10–20)")).toBeEnabled();
    await user.click(screen.getByRole("button", { name: "Zurücksetzen" }));
    expect(stage()).toBeNull();
    expect(geometry().linesPerColumn).toBe(61);
    expect(localStorage.getItem(BOOK_EDITION_KEY)).toBe("7");
    await user.keyboard("{Escape}");
    open();
    await user.selectOptions(screen.getByLabelText("Seitenaufteilung:"), "");
    expect(localStorage.getItem(BOOK_EDITION_KEY)).toBeNull();
    openSettings();
    expect(lines()).toHaveValue(61);
    expect(lines()).toBeEnabled();
  });

  it("offers the text of the pages on a phone, where the page bar has no room", () => {
    openBook();
    expect(screen.queryByLabelText("Text:")).not.toBeInTheDocument();
    cleanup();
    vi.stubGlobal("matchMedia", (query: string) => ({
      matches: query === "(width < 48rem)",
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
    }));
    openBook();
    const label = `${i18n.t("bible.book.text.label")}:`;
    fireEvent.change(screen.getByLabelText(label), { target: { value: "original" } });
    expect(localStorage.getItem("uw.book.text")).toBe('"original"');
    expect(screen.getByLabelText(label)).toHaveValue("original");
  });
});
