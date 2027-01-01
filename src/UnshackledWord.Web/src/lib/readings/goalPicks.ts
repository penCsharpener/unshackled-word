import type { TFunction } from "i18next";
import type { PickerEntry } from "@/components/CreatablePicker";
import { authorName } from "@/lib/library/form";
import type { Book } from "@/lib/library/types";
import { type GoalReading, goalBookIds, type StudyGoal } from "./goalTypes";
import type { Reading } from "./types";

/** A picked book of a goal, with what it brings along. */
export interface GoalPick extends PickerEntry {
  /** Pages it adds to the goal; 0 when it does not count (given up). */
  pagesTotal: number;
  pagesRead: number;
  /** Open readings with pages: their pages of today are part of the number per day. */
  openReadings: number[];
}

type Part = Pick<GoalReading, "readingId" | "state" | "pagesTotal" | "pagesRead">;

const partOf = ({ id, state, numbers }: Reading): Part => ({
  readingId: id,
  state,
  pagesTotal: numbers.pagesTotal,
  pagesRead: numbers.pagesRead,
});

/** The reading a goal takes over: the open one, else the last closed one if it was read. Mirrors the server. */
function taken(readings: Reading[], bookId: number): Reading | undefined {
  const own = readings
    .filter((reading) => reading.book.id === bookId)
    .sort(
      (a, b) =>
        Number(b.state === "open") - Number(a.state === "open") ||
        (b.closedOn ?? "").localeCompare(a.closedOn ?? "") ||
        b.id - a.id,
    );
  return own[0]?.state === "abandoned" ? undefined : own[0];
}

/** `parts` empty: the book starts at zero, with `pages` pages. */
function pick(
  t: TFunction,
  book: { id: number; title: string; authors: Book["authors"] },
  parts: Part[],
  pages: number,
): GoalPick {
  const counted = parts.filter((part) => part.state !== "abandoned");
  const pagesTotal =
    parts.length === 0 ? pages : counted.reduce((sum, part) => sum + part.pagesTotal, 0);
  const pagesRead = counted.reduce((sum, part) => sum + part.pagesRead, 0);
  const note =
    parts.length === 0
      ? t("studyGoals.entersNew", { count: pagesTotal })
      : counted.length === 0
        ? t("studyGoals.notCounted")
        : counted.every((part) => part.state === "finished")
          ? t("studyGoals.entersRead", { count: pagesTotal })
          : t("studyGoals.entersCurrent", { read: pagesRead, count: pagesTotal });
  return {
    id: book.id,
    label: book.title,
    detail: `${book.authors.map(authorName).join("; ")} · ${note}`,
    pagesTotal,
    pagesRead,
    openReadings: counted
      .filter((part) => part.state === "open" && part.pagesRead > 0)
      .map((part) => part.readingId),
  };
}

/** A hit of the library search. */
export function pickBook(t: TFunction, book: Book, readings: Reading[]): GoalPick {
  const reading = taken(readings, book.id);
  return pick(t, book, reading ? [partOf(reading)] : [], book.lastPage - book.firstPage + 1);
}

/** The books a goal has, each once. */
export function goalPicks(t: TFunction, goal: StudyGoal): GoalPick[] {
  return goalBookIds(goal).map((id) => {
    const parts = goal.readings.filter((reading) => reading.book.id === id);
    return pick(t, (parts[0] as GoalReading).book, parts, 0);
  });
}
