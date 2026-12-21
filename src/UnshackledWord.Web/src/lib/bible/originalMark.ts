import { type MouseEvent, useSyncExternalStore } from "react";
import type { WordSelectionStore } from "./wordSelection";

/** A click on the original word `id`. */
export type OriginalSelectHandler = (id: number, event: MouseEvent) => void;

const subscribeNothing = () => () => {};

/** Mark and mapping of one original word; the word re-renders only when they change. */
export function useOriginalWord(store: WordSelectionStore | undefined, id: number) {
  const subscribe = store?.subscribe ?? subscribeNothing;
  return {
    mark: useSyncExternalStore(subscribe, () => store?.markOfOriginal(id)),
    mapped: useSyncExternalStore(subscribe, () => store?.germanKeyOf(id) !== undefined),
  };
}
