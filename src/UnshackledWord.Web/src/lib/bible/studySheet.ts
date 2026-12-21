import { useSyncExternalStore } from "react";
import type { StudyTool } from "./readerLayout";

/** Tab of the study sheet: the word detail or one tool; the LXX is a sub-tab of "original" (Grundtext). */
export type SheetTab = "word" | StudyTool;
export type SheetView = "peek" | "expanded";

export interface StudySheetState {
  /** Opened with the dock; a sheet that only shows an open word is not `docked`. */
  readonly docked: boolean;
  readonly tab: SheetTab;
  readonly view: SheetView;
}

const CLOSED: StudySheetState = { docked: false, tab: "word", view: "peek" };
const NO_TOOLS: readonly StudyTool[] = [];

/**
 * State of the study sheet and the tools it has asked for, outside React (like `WordSelectionStore`): opening the sheet or
 * switching its tab re-renders the dock and the sheet, not the page. The page only follows `requested`, which grows when a
 * tool is opened for the first time, so that the chapter data of that tool is fetched.
 */
export class StudySheetStore {
  private state: StudySheetState = CLOSED;
  private asked: readonly StudyTool[] = NO_TOOLS;
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  snapshot = (): StudySheetState => this.state;
  /** The tools opened so far; a new array only when one is added. */
  requested = (): readonly StudyTool[] => this.asked;

  /** The dock: the sheet for the active verse on the tab of that tool, in its expanded view. */
  open(tab: SheetTab): void {
    this.ask(tab);
    this.set({ docked: true, tab, view: "expanded" });
  }

  setTab(tab: SheetTab): void {
    if (tab === this.state.tab) return;
    this.ask(tab);
    this.set({ ...this.state, tab });
  }

  setView(view: SheetView): void {
    if (view !== this.state.view) this.set({ ...this.state, view });
  }

  /** Keeps the sheet up although no word is open (the verse was stepped). */
  dock(): void {
    if (!this.state.docked) this.set({ ...this.state, docked: true });
  }

  close(): void {
    this.set(CLOSED);
  }

  private ask(tab: SheetTab): void {
    if (tab === "word" || this.asked.includes(tab)) return;
    this.asked = [...this.asked, tab];
  }

  private set(next: StudySheetState): void {
    const same =
      next.docked === this.state.docked &&
      next.tab === this.state.tab &&
      next.view === this.state.view;
    if (same) return;
    this.state = next;
    for (const listener of this.listeners) listener();
  }
}

export const useStudySheet = (store: StudySheetStore): StudySheetState =>
  useSyncExternalStore(store.subscribe, store.snapshot);

/** Only the tools the sheet has asked for; the page re-renders when a new one is added. */
export const useRequestedTools = (store: StudySheetStore): readonly StudyTool[] =>
  useSyncExternalStore(store.subscribe, store.requested);
