import { useSyncExternalStore } from "react";
import {
  type AgentChoice,
  createAgentChoiceStore,
  useAgentChoiceOf,
} from "@/lib/agent/choiceStore";

// Profile and model of the German Strong's translation (roadmap 0036.3), shared by the Strong's page and the bulk run card
// and remembered in this browser. A module store: the picker subscribes to the whole choice, the text blocks only to
// "is a profile chosen" and read the rest when a button is pressed, so changing the model re-renders no text block.

export type { AgentChoice };

export const strongsGermanAgentChoice = createAgentChoiceStore("uw.strongsGerman.agent");

/** The choice now (for a button handler; does not subscribe). */
export function readAgentChoice(): AgentChoice {
  return strongsGermanAgentChoice.read();
}

/** Sets and remembers the choice; only subscribers re-render. */
export function setAgentChoice(next: AgentChoice): void {
  strongsGermanAgentChoice.set(next);
}

/** Tests: forget the choice. */
export function resetAgentChoice(): void {
  strongsGermanAgentChoice.reset();
}

/** The whole choice (the picker). */
export function useAgentChoice(): AgentChoice {
  return useAgentChoiceOf(strongsGermanAgentChoice);
}

/** Only whether a profile is chosen (the translate buttons). */
export function useHasAgentProfile(): boolean {
  return useSyncExternalStore(
    strongsGermanAgentChoice.subscribe,
    () => strongsGermanAgentChoice.read().profile !== undefined,
  );
}
