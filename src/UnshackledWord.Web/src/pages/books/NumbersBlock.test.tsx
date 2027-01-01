import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it } from "vitest";
import "@/i18n";
import { localToday } from "@/lib/readings/rules";
import { SKIPPED_DAYS_KEY, setCountSkippedDays } from "@/lib/readings/skippedDays";
import type { ReadingNumbers } from "@/lib/readings/types";
import { NumbersBlock } from "./NumbersBlock";

const inDays = (days: number) => {
  const date = new Date(`${localToday()}T12:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
};

const DUE = { on: inDays(9), pagesPerDay: 25, today: 10, overdueDays: 0 };

/** The worked example of the roadmap: 60 of 300 pages on three reading days in four. */
const EXAMPLE: ReadingNumbers = {
  pagesTotal: 300,
  pagesRead: 60,
  pagesRemaining: 240,
  readingDays: 3,
  perCalendarDay: { pages: 15, finishOn: inDays(16) },
  perReadingDay: { pages: 20, finishOn: inDays(12) },
  due: DUE,
};

const show = (numbers: Partial<ReadingNumbers> = {}) =>
  render(<NumbersBlock numbers={{ ...EXAMPLE, ...numbers }} />);
const text = (value: string | RegExp) => screen.getByText(value);

afterEach(() => {
  setCountSkippedDays(true);
  localStorage.removeItem(SKIPPED_DAYS_KEY);
});

describe("NumbersBlock", () => {
  it("switches between the forecasts everywhere and keeps the choice", async () => {
    const first = show();
    const second = show();
    expect(screen.getAllByText("in 16 Tagen")).toHaveLength(2);
    expect(screen.getAllByText(/7 Tage nach dem Termin/)).toHaveLength(2);
    expect(screen.getAllByText(/wenn du weiterliest wie bisher \(aus 3 Lesetagen\)/)).toHaveLength(
      2,
    );
    expect(screen.getAllByText(/Wenn du ab jetzt jeden Tag liest: in 12 Tagen/)).toHaveLength(2);
    expect(screen.getAllByText("25 Seiten pro Tag")).toHaveLength(2);
    expect(screen.getAllByText("10 von 25 Seiten")).toHaveLength(2);

    await userEvent.click(screen.getAllByRole("switch")[0] as HTMLElement);
    expect(screen.getAllByText("in 12 Tagen")).toHaveLength(2);
    expect(screen.getAllByText(/3 Tage nach dem Termin/)).toHaveLength(2);
    expect(localStorage.getItem(SKIPPED_DAYS_KEY)).toBe("false");

    first.unmount();
    second.unmount();
    show();
    expect(screen.getByRole("switch")).toHaveAttribute("aria-checked", "false");
    expect(text("in 12 Tagen")).toBeInTheDocument();
  });

  it("states the days before and on the due date", () => {
    const { unmount } = show({ due: { ...DUE, on: inDays(17) } });
    expect(text(/1 Tag vor dem Termin/)).toBeInTheDocument();
    unmount();
    show({ due: { ...DUE, on: inDays(16) } });
    expect(text(/genau zum Termin/)).toBeInTheDocument();
  });

  it.each([
    [1, "bisher ist es einer."],
    [2, "bisher sind es zwei."],
  ])("says what a forecast needs after %i reading days", (readingDays, rest) => {
    show({
      readingDays,
      noForecast: "tooFewReadingDays",
      perCalendarDay: { pages: 1 },
      perReadingDay: { pages: 20 },
    });
    expect(text("Noch keine Prognose")).toBeInTheDocument();
    expect(text(new RegExp(rest))).toBeInTheDocument();
    expect(text("1 Seite")).toBeInTheDocument();
  });

  it("says that there is no recent reading", () => {
    show({
      readingDays: 0,
      noForecast: "noRecentReading",
      perCalendarDay: undefined,
      perReadingDay: undefined,
    });
    expect(text("Noch kein Tempo")).toBeInTheDocument();
    expect(text(/bisher gibt es keinen/)).toBeInTheDocument();
  });

  it("shows the forecast of one speed when only the other lies too far ahead", async () => {
    show({ noForecast: "tooFarAhead", perCalendarDay: { pages: 0.1 } });
    expect(text("Kein Datum")).toBeInTheDocument();
    expect(text(/mehr als zehn Jahre entfernt/)).toBeInTheDocument();
    expect(text(/Wenn du ab jetzt jeden Tag liest: in 12 Tagen/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("switch"));
    expect(text("in 12 Tagen")).toBeInTheDocument();
    expect(text("Wenn du weiterliest wie bisher: in mehr als zehn Jahren.")).toBeInTheDocument();
  });

  it("states an overdue date and today's reached goal plainly", () => {
    const { unmount } = show({ due: { on: inDays(-3), today: 0, overdueDays: 3 } });
    expect(text("Seit 3 Tagen fällig")).toBeInTheDocument();
    expect(text(/offen sind 240 Seiten/)).toBeInTheDocument();
    expect(screen.queryByText(/pro Tag$/)).not.toBeInTheDocument();
    unmount();
    show({ due: { ...DUE, today: 25 } });
    expect(text("Für heute geschafft.")).toBeInTheDocument();
  });
});
