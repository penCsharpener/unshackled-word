import { useCallback, useState } from "react";

/** Reader setting "Lesefortschritt", kept in this browser (default on; only offered when signed in). */
export const READING_TRACKING_KEY = "uw.reading.tracking";

function readTracking(): boolean {
  try {
    return localStorage.getItem(READING_TRACKING_KEY) !== "false";
  } catch {
    return true;
  }
}

export function useReadingTracking() {
  const [tracking, setState] = useState(readTracking);
  const setTracking = useCallback((value: boolean) => {
    try {
      localStorage.setItem(READING_TRACKING_KEY, String(value));
    } catch {
      // storage unavailable: the choice only lasts for this page view
    }
    setState(value);
  }, []);
  return { tracking, setTracking };
}

export const READING_FAB_POSITIONS = ["off", "left", "centre", "right"] as const;
export type ReadingFabPosition = (typeof READING_FAB_POSITIONS)[number];

/** Reader setting "Schwebeknopf", kept in this browser (default off). */
export const READING_FAB_KEY = "uw.reading.fab";

function readFabPosition(): ReadingFabPosition {
  try {
    const stored = localStorage.getItem(READING_FAB_KEY);
    return READING_FAB_POSITIONS.find((position) => position === stored) ?? "off";
  } catch {
    return "off";
  }
}

export function useReadingFabPosition() {
  const [position, setState] = useState(readFabPosition);
  const setPosition = useCallback((value: ReadingFabPosition) => {
    try {
      localStorage.setItem(READING_FAB_KEY, value);
    } catch {
      // storage unavailable: the choice only lasts for this page view
    }
    setState(value);
  }, []);
  return { position, setPosition };
}
