import { type MouseEvent, useSyncExternalStore } from "react";
import type { WordSelectionStore } from "./wordSelection";

/** A click on the original word `id`. */
export type OriginalSelectHandler = (id: number, event: MouseEvent) => void;

const subscribeNothing = () => () => {};

/** Mark and mapping of one original word (`lxx`: of a Septuagint word, which has no mapping); the word re-renders only when they change. */
export function useOriginalWord(store: WordSelectionStore | undefined, id: number, lxx = false) {
  const subscribe = store?.subscribe ?? subscribeNothing;
  return {
    mark: useSyncExternalStore(subscribe, () =>
      lxx ? store?.markOfLxx(id) : store?.markOfOriginal(id),
    ),
    mapped: useSyncExternalStore(subscribe, () => !lxx && store?.germanKeyOf(id) !== undefined),
  };
}
