import { useCallback, useState } from "react";
import { useMediaQuery } from "@/lib/useMediaQuery";
import type { ParadigmView } from "./paradigm";

/** `localStorage` keys of the grammar page's display switches (roadmap 0037.3f, 04-paradigms.md). */
export const GRAMMAR_DISPLAY_KEYS = {
  hideEmpty: "uw.grammar.hideEmpty",
  showAdded: "uw.grammar.showAdded",
  showRows: "uw.grammar.showRows",
  showGloss: "uw.grammar.showGloss",
  view: "uw.grammar.view",
} as const;

function read(key: string): string | null {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
}

function write(key: string, value: string): void {
  try {
    localStorage.setItem(key, value);
  } catch {
    // storage unavailable: the choice only lasts for this page view
  }
}

/** An on/off display switch kept in this browser (default off, or `fallback` while nothing is stored). */
export function useStoredFlag(key: string, fallback = false): [boolean, (value: boolean) => void] {
  const [value, setState] = useState(() => {
    const stored = read(key);
    return stored === null ? fallback : stored === "true";
  });
  const set = useCallback(
    (next: boolean) => {
      write(key, String(next));
      setState(next);
    },
    [key],
  );
  return [value, set];
}

/** "kompakt / je Tempus": a stored choice wins; otherwise "je Tempus" below `md` and "kompakt" from `md` up. */
export function useParadigmView(): [ParadigmView, (view: ParadigmView) => void] {
  const wide = useMediaQuery("(min-width: 48rem)");
  const [chosen, setChosen] = useState<ParadigmView | null>(() => {
    const stored = read(GRAMMAR_DISPLAY_KEYS.view);
    return stored === "compact" || stored === "perTense" ? stored : null;
  });
  const set = useCallback((view: ParadigmView) => {
    write(GRAMMAR_DISPLAY_KEYS.view, view);
    setChosen(view);
  }, []);
  return [chosen ?? (wide ? "compact" : "perTense"), set];
}
