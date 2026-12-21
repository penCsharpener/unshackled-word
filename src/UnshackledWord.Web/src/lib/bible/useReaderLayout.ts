import { useSyncExternalStore } from "react";
import { layoutQuery, pickReaderLayout, READER_LAYOUTS, type ReaderLayout } from "./readerLayout";

const supported = () => typeof window.matchMedia === "function";

function subscribe(onChange: () => void) {
  if (!supported()) return () => {};
  const media = READER_LAYOUTS.map((layout) => window.matchMedia(layoutQuery(layout)));
  for (const m of media) m.addEventListener("change", onChange);
  return () => {
    for (const m of media) m.removeEventListener("change", onChange);
  };
}

const current = () => pickReaderLayout((query) => supported() && window.matchMedia(query).matches);

/** Columns of the reader and the place of the word detail for the current viewport width. */
export function useReaderLayout(): ReaderLayout {
  return useSyncExternalStore(subscribe, current, () => READER_LAYOUTS[0]);
}
