import {
  type FocusEvent as ReactFocusEvent,
  type MouseEvent as ReactMouseEvent,
  useRef,
  useState,
} from "react";
import type { ActiveVerseStore } from "@/lib/bible/activeVerse";
import { wordElement } from "@/lib/bible/revealWord";
import { StudySheetStore, useRequestedTools } from "@/lib/bible/studySheet";
import { type ReaderWordRef, WordSelectionStore } from "@/lib/bible/wordSelection";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import type { WordDetailActions } from "./WordDetailPanel";

/**
 * The stores both reader views keep outside React: the open and hovered word (roadmap 0039.1f) and the study sheet of
 * small screens. Selecting a word or opening the sheet does not re-render the page.
 */
export function useReaderStores() {
  const [words] = useState(() => new WordSelectionStore());
  const [sheet] = useState(() => new StudySheetStore());
  const sheetTools = useRequestedTools(sheet);
  return { words, sheet, sheetTools };
}

export interface WordControlsOptions {
  words: WordSelectionStore;
  sheet: StudySheetStore;
  activeVerse: ActiveVerseStore;
  /** Brings a verse chosen in the study sheet into view. */
  showVerse: (verse: number) => void;
  /** The last press on a word was a touch: its emulated mouse events do not count as hovering. */
  isTouch: () => boolean;
  /** Focus for the word stepped to with the arrows; default: at once (in the book view its page may not be shown yet). */
  focusStepped?: (key: string) => void;
  /** Before a click on an original word opens its German word. */
  onSelectOriginal?: () => void;
  /** Note on the verse; absent = no note buttons. */
  note?: (verse: number) => void;
  /** Mapping editor at the word; absent = no such button. */
  editMapping?: (word: ReaderWordRef) => void;
}

/** Word selection and word detail of the reader, the same in the running text and in the book view. */
export function useWordControls(options: WordControlsOptions) {
  const { words, sheet, activeVerse } = options;
  /** The word takes the focus back without counting as hovered. */
  const restoringFocus = useRef(false);
  function focusWord(key: string) {
    restoringFocus.current = true;
    wordElement(key)?.focus({ preventScroll: true });
    restoringFocus.current = false;
  }
  function hoverWord(event: ReactMouseEvent | ReactFocusEvent, key: string) {
    if (event.type === "focus") {
      // after a click the focus says nothing: only the keyboard focus counts as hovering
      if (restoringFocus.current || !event.currentTarget.matches(":focus-visible")) return;
    } else if (options.isTouch() || ("buttons" in event && event.buttons !== 0)) {
      return;
    }
    words.hover(key);
  }

  /** The detail was opened with Enter or by a screen reader: it takes the focus. */
  const detailTakesFocus = useRef(false);
  function toggleWord(key: string, event: Pick<ReactMouseEvent, "detail">) {
    words.toggle(key);
    detailTakesFocus.current = event.detail === 0 && words.selected()?.key === key;
  }
  function stepWord(step: -1 | 1) {
    const next = words.neighbour(step);
    if (!next) return;
    const onWord = document.activeElement?.closest("[data-word-trigger]");
    words.select(next.key);
    if (onWord) (options.focusStepped ?? focusWord)(next.key);
  }
  function closeWord() {
    const key = words.selected()?.key;
    const { tab } = sheet.snapshot();
    // a sheet of the dock gives the focus back to its dock button, if the focus was in the sheet
    const inSheet = document.activeElement?.closest("[data-study-sheet]") != null;
    words.close();
    sheet.close();
    if (key !== undefined) focusWord(key);
    else if (inSheet) {
      const dockTool = tab === "lxx" ? "original" : tab;
      document.querySelector<HTMLElement>(`.study-dock [data-tool="${dockTool}"]`)?.focus();
    }
  }
  /** The verse before or after in the study sheet; the sheet stays up and the verse is scrolled above it. */
  function stepVerse(step: -1 | 1) {
    const verse = activeVerse.neighbour(step);
    if (verse !== undefined) showVerse(verse, true);
  }
  /** Makes a verse the active one and brings it into view; the word closes, the sheet it was chosen in stays up. */
  function showVerse(verse: number, inSheet: boolean) {
    if (inSheet) sheet.dock();
    words.close();
    activeVerse.select(verse);
    options.showVerse(verse);
  }
  const detailActions: WordDetailActions = useStableCallbacks({
    close: closeWord,
    stepVerse,
    step: stepWord,
    note: (verse: number) => options.note?.(verse),
    editMapping: (word: ReaderWordRef) => options.editMapping?.(word),
  });
  const { selectOriginal, goToVerse } = useStableCallbacks({
    goToVerse: showVerse,
    /** A click on an original word opens the German word it is mapped to; without a mapping nothing happens. */
    selectOriginal: (id: number, event: ReactMouseEvent) => {
      const key = words.germanKeyOf(id);
      if (key === undefined) return;
      options.onSelectOriginal?.();
      toggleWord(key, event);
    },
  });

  /** Escape closes the detail or the sheet. True when it did. */
  function escapeKey(event: KeyboardEvent): boolean {
    if (event.key !== "Escape" || !(words.selected() || sheet.snapshot().docked)) return false;
    event.preventDefault();
    detailActions.close();
    return true;
  }
  /** While a word is selected the arrows step through the words. True while one is: the keys belong to it. */
  function wordKeys(event: KeyboardEvent): boolean {
    if (!words.selected()) return false;
    if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
      event.preventDefault();
      detailActions.step(event.key === "ArrowLeft" ? -1 : 1);
    }
    return true;
  }
  const keys = useStableCallbacks({ escapeKey, wordKeys });

  return {
    detailActions,
    detailTakesFocus,
    toggleWord,
    hoverWord,
    selectOriginal,
    goToVerse,
    focusWord,
    ...keys,
  };
}
