import { useSyncExternalStore } from "react";

/** "Ausgelassene Tage mitzählen" (roadmap 0047.6f): on by default, per device, one value for every view. */
export const SKIPPED_DAYS_KEY = "uw.books.skippedDays";

const listeners = new Set<() => void>();
/** Used when storage is unavailable. */
let memory = true;

function read(): boolean {
  try {
    return localStorage.getItem(SKIPPED_DAYS_KEY) !== "false";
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

export function setCountSkippedDays(value: boolean): void {
  memory = value;
  try {
    localStorage.setItem(SKIPPED_DAYS_KEY, String(value));
  } catch {
    // storage unavailable: the choice only lasts for this page view
  }
  for (const listener of listeners) listener();
}

export function useCountSkippedDays(): boolean {
  return useSyncExternalStore(subscribe, read);
}
