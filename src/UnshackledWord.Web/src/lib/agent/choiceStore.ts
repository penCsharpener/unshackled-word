import { useSyncExternalStore } from "react";
import { DEFAULT_MODEL } from "./models";

/** Profile and model of an agent run picker, remembered in this browser. */
export interface AgentChoice {
  /** Profile name of `AgentMapping:Profiles`; absent until the picker knows the usable profiles. */
  profile?: string;
  /** `DEFAULT_MODEL` ("") = the profile's model. */
  model: string;
}

/** A module store of one remembered agent choice (`StrongsGermanAgentFields` prop `store`). */
export interface AgentChoiceStore {
  /** The choice now (for a button handler; does not subscribe). */
  read: () => AgentChoice;
  /** Sets and remembers the choice; only subscribers re-render. */
  set: (next: AgentChoice) => void;
  /** Tests: forget the choice. */
  reset: () => void;
  subscribe: (listener: () => void) => () => void;
}

/**
 * One store per use (German Strong's texts, LXX bulk tagging), each under its own localStorage key. A module store: the picker
 * subscribes to the whole choice, other parts only to what they need, so changing the model re-renders nothing else.
 */
export function createAgentChoiceStore(storageKey: string): AgentChoiceStore {
  const listeners = new Set<() => void>();

  function load(): AgentChoice {
    try {
      const raw = localStorage.getItem(storageKey);
      const parsed = raw ? (JSON.parse(raw) as Partial<AgentChoice>) : {};
      return {
        profile: typeof parsed.profile === "string" ? parsed.profile : undefined,
        model: typeof parsed.model === "string" ? parsed.model : DEFAULT_MODEL,
      };
    } catch {
      return { model: DEFAULT_MODEL };
    }
  }

  let current: AgentChoice = load();
  const notify = () => {
    for (const listener of listeners) listener();
  };

  return {
    read: () => current,
    set: (next) => {
      if (next.profile === current.profile && next.model === current.model) return;
      current = next;
      try {
        localStorage.setItem(storageKey, JSON.stringify(next));
      } catch {
        // storage unavailable: the choice only lasts for this page view
      }
      notify();
    },
    reset: () => {
      try {
        localStorage.removeItem(storageKey);
      } catch {
        // ignore
      }
      current = { model: DEFAULT_MODEL };
      notify();
    },
    subscribe: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
  };
}

/** The whole choice of a store (the picker). */
export function useAgentChoiceOf(store: AgentChoiceStore): AgentChoice {
  return useSyncExternalStore(store.subscribe, store.read);
}
