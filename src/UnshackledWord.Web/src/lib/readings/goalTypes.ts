// Mirrors `Domain.WebApi/Books/StudyGoalContracts.cs` (roadmap 0047); nulls are omitted.
import type { Author } from "@/lib/library/types";
import type { ReadingNumbers, ReadingState } from "./types";

/** The most books of a goal, `StudyGoalRules.MaxBooks` of the server. */
export const MAX_GOAL_BOOKS = 50;
export const MAX_GOAL_NAME = 120;

export interface GoalBook {
  id: number;
  title: string;
  subtitle?: string;
  authors: Author[];
}

export interface GoalReading {
  readingId: number;
  state: ReadingState;
  fromPage: number;
  toPage: number;
  dueDate?: string;
  pagesTotal: number;
  pagesRead: number;
  book: GoalBook;
  /** The book's own due date lies after the goal's. */
  dueAfterGoal: boolean;
}

export interface StudyGoal {
  id: number;
  name: string;
  /** `yyyy-MM-dd` */
  dueDate: string;
  state: ReadingState;
  createdAt: string;
  numbers: ReadingNumbers;
  /** After a merge of books two of them can be of one book. */
  readings: GoalReading[];
}

export interface GoalInput {
  name: string;
  dueDate: string;
  bookIds: number[];
}

/** Replaces all of it, so the unchanged values are sent too. */
export interface GoalChange extends GoalInput {
  state: ReadingState;
}

/** Each book once. */
export const goalBookIds = (goal: StudyGoal): number[] => [
  ...new Set(goal.readings.map((reading) => reading.book.id)),
];
