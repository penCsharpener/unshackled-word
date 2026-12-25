import { useSyncExternalStore } from "react";

/** Speaker colours of the reader (roadmap 0041.4f): off (default), only Jesus, or all speakers. */
export const SPEAKER_SETTINGS = ["off", "jesus", "all"] as const;
export type SpeakerSetting = (typeof SPEAKER_SETTINGS)[number];

export const SPEAKER_SETTING_KEY = "uw.reader.speakers";

const listeners = new Set<() => void>();
/** Used when storage is unavailable. */
let memory: SpeakerSetting = "off";

const parse = (value: string | null): SpeakerSetting =>
  SPEAKER_SETTINGS.find((s) => s === value) ?? "off";

function read(): SpeakerSetting {
  try {
    return parse(localStorage.getItem(SPEAKER_SETTING_KEY));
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

export function setSpeakerSetting(setting: SpeakerSetting): void {
  memory = setting;
  try {
    localStorage.setItem(SPEAKER_SETTING_KEY, setting);
  } catch {
    // storage unavailable: the choice only lasts for this page view
  }
  for (const listener of listeners) listener();
}

export function useSpeakerSetting(): SpeakerSetting {
  return useSyncExternalStore(subscribe, read);
}
