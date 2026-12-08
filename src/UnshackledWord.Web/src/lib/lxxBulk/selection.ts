import { useSyncExternalStore } from "react";

// Chapters selected on the LXX bulk tagging tab (keys from `chapterKey`). A module store, so the selection survives a tab switch
// inside the maintainer page; every change makes a new set, and the heatmap re-renders only the cells whose state changed.

const listeners = new Set<() => void>();
let selected: ReadonlySet<string> = new Set();

function set(next: ReadonlySet<string>) {
  selected = next;
  for (const listener of listeners) listener();
}

export const lxxBulkSelection = {
  get: (): ReadonlySet<string> => selected,
  /** Adds or removes one chapter. */
  toggle: (key: string) => {
    const next = new Set(selected);
    if (!next.delete(key)) next.add(key);
    set(next);
  },
  /** A whole book: all of `keys` selected → removes them, else adds the missing ones. */
  toggleAll: (keys: readonly string[]) => {
    if (keys.length === 0) return;
    const next = new Set(selected);
    if (keys.every((key) => next.has(key))) for (const key of keys) next.delete(key);
    else for (const key of keys) next.add(key);
    set(next);
  },
  clear: () => {
    if (selected.size > 0) set(new Set());
  },
  subscribe: (listener: () => void) => {
    listeners.add(listener);
    return () => listeners.delete(listener);
  },
};

export function useLxxBulkSelection(): ReadonlySet<string> {
  return useSyncExternalStore(lxxBulkSelection.subscribe, lxxBulkSelection.get);
}
