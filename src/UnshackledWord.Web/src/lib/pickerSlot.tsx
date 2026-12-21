import { createContext, type ReactNode, useContext, useState } from "react";

/**
 * Two empty containers in the header: the middle one holds the book picker, the one before the user menu
 * the reader tools (level slider, column buttons). A page renders into them with a portal.
 */
const SlotContext = createContext<HTMLElement | null>(null);
const SetSlotContext = createContext<(element: HTMLElement | null) => void>(() => {});
const ToolsSlotContext = createContext<HTMLElement | null>(null);
const SetToolsSlotContext = createContext<(element: HTMLElement | null) => void>(() => {});

export function PickerSlotProvider({ children }: { children: ReactNode }) {
  const [slot, setSlot] = useState<HTMLElement | null>(null);
  const [toolsSlot, setToolsSlot] = useState<HTMLElement | null>(null);
  return (
    <SetSlotContext.Provider value={setSlot}>
      <SlotContext.Provider value={slot}>
        <SetToolsSlotContext.Provider value={setToolsSlot}>
          <ToolsSlotContext.Provider value={toolsSlot}>{children}</ToolsSlotContext.Provider>
        </SetToolsSlotContext.Provider>
      </SlotContext.Provider>
    </SetSlotContext.Provider>
  );
}

/** The middle of the header (book picker). */
export function usePickerSlot(): HTMLElement | null {
  return useContext(SlotContext);
}

/** Ref callback for the header's middle slot element. */
export function useSetPickerSlot(): (element: HTMLElement | null) => void {
  return useContext(SetSlotContext);
}

/** The reader tools of the header, before the user menu. */
export function useToolsSlot(): HTMLElement | null {
  return useContext(ToolsSlotContext);
}

/** Ref callback for the header's tools slot element. */
export function useSetToolsSlot(): (element: HTMLElement | null) => void {
  return useContext(SetToolsSlotContext);
}
