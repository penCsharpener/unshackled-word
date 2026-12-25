import { useCallback, useEffect, useState } from "react";
import regularUrl from "@/assets/fonts/eb-garamond/EBGaramond-Regular.woff2?url";
import semiboldUrl from "@/assets/fonts/eb-garamond/EBGaramond-SemiBold.woff2?url";
import { loadHyphenation } from "./hyphenation";

/** The font of the book view (`--font-book`, `@font-face` in `index.css`). */
export const BOOK_FONT_FAMILY = "EB Garamond";

const FACES = [
  { weight: "400", url: regularUrl },
  { weight: "600", url: semiboldUrl },
] as const;

let pending: Promise<void> | undefined;
let failed = false;

async function load(): Promise<void> {
  if (!failed) {
    const loaded = await Promise.all(
      FACES.map(({ weight }) => document.fonts.load(`${weight} 1em "${BOOK_FONT_FAMILY}"`)),
    );
    if (loaded.some((faces) => faces.length === 0)) throw new Error("book font missing");
    return;
  }
  // a failed @font-face stays failed: a retry adds fresh faces
  await Promise.all(
    FACES.map(async ({ weight, url }) => {
      const face = new FontFace(BOOK_FONT_FAMILY, `url("${url}")`, { weight });
      await face.load();
      document.fonts.add(face);
    }),
  );
}

/**
 * Resolves once both weights can be measured and drawn and words can be hyphenated: everything the line breaking needs.
 * Never resolves with a fallback font.
 */
export function loadBookFont(): Promise<void> {
  pending ??= Promise.all([load(), loadHyphenation()])
    .then(() => undefined)
    .catch((error: unknown) => {
      pending = undefined;
      failed = true;
      throw error;
    });
  return pending;
}

export type BookFontStatus = "loading" | "ready" | "error";

export function useBookFont() {
  const [status, setStatus] = useState<BookFontStatus>("loading");
  const [attempt, setAttempt] = useState(0);
  // biome-ignore lint/correctness/useExhaustiveDependencies: a new attempt loads again
  useEffect(() => {
    let live = true;
    setStatus("loading");
    loadBookFont().then(
      () => live && setStatus("ready"),
      () => live && setStatus("error"),
    );
    return () => {
      live = false;
    };
  }, [attempt]);
  const retry = useCallback(() => setAttempt((n) => n + 1), []);
  return { status, retry };
}
