import { useSyncExternalStore } from "react";

/** How the reader shows the text: running text (default) or the book view (roadmap 0040). */
export type ReaderView = "flow" | "book";

export const READER_VIEW_KEY = "uw.reader.view";

const listeners = new Set<() => void>();
/** Used when storage is unavailable. */
let memory: ReaderView = "flow";

function read(): ReaderView {
  try {
    return localStorage.getItem(READER_VIEW_KEY) === "book" ? "book" : "flow";
  } catch {
    return memory;
  }
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function setReaderView(view: ReaderView): void {
  memory = view;
  try {
    localStorage.setItem(READER_VIEW_KEY, view);
  } catch {
    // storage unavailable: the choice only lasts for this page view
  }
  for (const listener of listeners) listener();
}

export function useReaderView(): ReaderView {
  return useSyncExternalStore(subscribe, read);
}
