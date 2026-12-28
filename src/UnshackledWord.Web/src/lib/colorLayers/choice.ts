import { useSyncExternalStore } from "react";
import { setSpeakerSetting } from "@/lib/bible/speakerSetting";

/** The colour layer the reader has switched on (roadmap 0044), per device. Never together with the speaker colours. */
const KEY = "uw.reader.colorLayer";

const listeners = new Set<() => void>();

function read(): number | undefined {
  try {
    const id = Number(window.localStorage.getItem(KEY));
    return Number.isInteger(id) && id > 0 ? id : undefined;
  } catch {
    return undefined;
  }
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function useActiveColorLayer(): number | undefined {
  return useSyncExternalStore(subscribe, read);
}

/** Switches a layer on, which switches the speaker colours off, or with `undefined` the layer off. */
export function setActiveColorLayer(id: number | undefined): void {
  if (id !== undefined) setSpeakerSetting("off");
  try {
    if (id === undefined) window.localStorage.removeItem(KEY);
    else window.localStorage.setItem(KEY, String(id));
  } catch {
    // private mode: the choice cannot be kept
  }
  for (const listener of listeners) listener();
}
