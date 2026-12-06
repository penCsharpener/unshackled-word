import { useSyncExternalStore } from "react";
import { DEFAULT_MODEL } from "@/lib/agent/models";

// Profile and model of the German Strong's translation (roadmap 0036.3), shared by the Strong's page and the bulk run card
// and remembered in this browser. A module store: the picker subscribes to the whole choice, the text blocks only to
// "is a profile chosen" and read the rest when a button is pressed, so changing the model re-renders no text block.

export interface AgentChoice {
  /** Profile name of `AgentMapping:Profiles`; absent until the picker knows the usable profiles. */
  profile?: string;
  /** `DEFAULT_MODEL` ("") = the profile's model. */
  model: string;
}

const STORAGE_KEY = "uw.strongsGerman.agent";
const listeners = new Set<() => void>();

function read(): AgentChoice {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    const parsed = raw ? (JSON.parse(raw) as Partial<AgentChoice>) : {};
    return {
      profile: typeof parsed.profile === "string" ? parsed.profile : undefined,
      model: typeof parsed.model === "string" ? parsed.model : DEFAULT_MODEL,
    };
  } catch {
    return { model: DEFAULT_MODEL };
  }
}

let current: AgentChoice = read();

/** The choice now (for a button handler; does not subscribe). */
export function readAgentChoice(): AgentChoice {
  return current;
}

/** Sets and remembers the choice; only subscribers re-render. */
export function setAgentChoice(next: AgentChoice): void {
  if (next.profile === current.profile && next.model === current.model) return;
  current = next;
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(next));
  } catch {
    // storage unavailable: the choice only lasts for this page view
  }
  for (const listener of listeners) listener();
}

/** Tests: forget the choice. */
export function resetAgentChoice(): void {
  try {
    localStorage.removeItem(STORAGE_KEY);
  } catch {
    // ignore
  }
  current = { model: DEFAULT_MODEL };
  for (const listener of listeners) listener();
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** The whole choice (the picker). */
export function useAgentChoice(): AgentChoice {
  return useSyncExternalStore(subscribe, readAgentChoice);
}

/** Only whether a profile is chosen (the translate buttons). */
export function useHasAgentProfile(): boolean {
  return useSyncExternalStore(subscribe, () => current.profile !== undefined);
}
