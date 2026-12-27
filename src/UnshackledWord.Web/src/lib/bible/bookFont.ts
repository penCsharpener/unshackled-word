import { useCallback, useEffect, useState } from "react";
import regularUrl from "@/assets/fonts/eb-garamond/EBGaramond-Regular.woff2?url";
import semiboldUrl from "@/assets/fonts/eb-garamond/EBGaramond-SemiBold.woff2?url";
import hebrewUrl from "@/assets/fonts/noto-serif-hebrew/NotoSerifHebrew-Regular.woff2?url";
import { loadHyphenation } from "./hyphenation";

/** The font of the book view (`--font-book`, `@font-face` in `index.css`). */
export const BOOK_FONT_FAMILY = "EB Garamond";
/** The font of Hebrew words in it (`--font-book-hebrew`). */
export const HEBREW_FONT_FAMILY = "Noto Serif Hebrew";

interface FontFile {
  weight: string;
  url: string;
}

/** Loads all faces of a family, never resolving with a fallback font; after a failure the next call tries again. */
function fontLoader(family: string, files: readonly FontFile[], also?: () => Promise<unknown>) {
  let pending: Promise<void> | undefined;
  let failed = false;
  const load = async () => {
    if (!failed) {
      const loaded = await Promise.all(
        files.map(({ weight }) => document.fonts.load(`${weight} 1em "${family}"`)),
      );
      if (loaded.some((faces) => faces.length === 0)) throw new Error("book font missing");
      return;
    }
    // a failed @font-face stays failed: a retry adds fresh faces
    await Promise.all(
      files.map(async ({ weight, url }) => {
        const face = new FontFace(family, `url("${url}")`, { weight });
        await face.load();
        document.fonts.add(face);
      }),
    );
  };
  return (): Promise<void> => {
    pending ??= Promise.all([load(), also?.()])
      .then(() => undefined)
      .catch((error: unknown) => {
        pending = undefined;
        failed = true;
        throw error;
      });
    return pending;
  };
}

/**
 * Resolves once both weights can be measured and drawn and words can be hyphenated: everything the line breaking needs.
 * Never resolves with a fallback font.
 */
export const loadBookFont = fontLoader(
  BOOK_FONT_FAMILY,
  [
    { weight: "400", url: regularUrl },
    { weight: "600", url: semiboldUrl },
  ],
  loadHyphenation,
);

const loadHebrewFont = fontLoader(HEBREW_FONT_FAMILY, [{ weight: "400", url: hebrewUrl }]);

export type BookFontStatus = "loading" | "ready" | "error";

function useFont(load: () => Promise<void>, wanted: boolean) {
  const [status, setStatus] = useState<BookFontStatus>("loading");
  const [attempt, setAttempt] = useState(0);
  // biome-ignore lint/correctness/useExhaustiveDependencies: a new attempt loads again
  useEffect(() => {
    if (!wanted) return;
    let live = true;
    setStatus((now) => (now === "ready" ? now : "loading"));
    load().then(
      () => live && setStatus("ready"),
      () => live && setStatus("error"),
    );
    return () => {
      live = false;
    };
  }, [load, wanted, attempt]);
  const retry = useCallback(() => setAttempt((n) => n + 1), []);
  return { status, retry };
}

export const useBookFont = () => useFont(loadBookFont, true);
/** `wanted`: Hebrew is shown; before that nothing is downloaded and the status stays "loading". */
export const useHebrewFont = (wanted: boolean) => useFont(loadHebrewFont, wanted);
