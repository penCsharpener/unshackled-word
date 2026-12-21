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
