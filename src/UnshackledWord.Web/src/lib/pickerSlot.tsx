import { createContext, type ReactNode, useContext, useState } from "react";

/**
 * Three empty containers in the header that a page fills with a portal (`HeaderSlot`): the middle one holds the book
 * picker, the version slot comes before the search and the tools slot (column switches) after it.
 */
type Slot = HTMLElement | null;
const SlotContext = createContext<Slot>(null);
const SetSlotContext = createContext<(element: Slot) => void>(() => {});
const VersionSlotContext = createContext<Slot>(null);
const SetVersionSlotContext = createContext<(element: Slot) => void>(() => {});
const ToolsSlotContext = createContext<Slot>(null);
const SetToolsSlotContext = createContext<(element: Slot) => void>(() => {});

export function PickerSlotProvider({ children }: { children: ReactNode }) {
  const [slot, setSlot] = useState<Slot>(null);
  const [versionSlot, setVersionSlot] = useState<Slot>(null);
  const [toolsSlot, setToolsSlot] = useState<Slot>(null);
  return (
    <SetSlotContext.Provider value={setSlot}>
      <SlotContext.Provider value={slot}>
        <SetVersionSlotContext.Provider value={setVersionSlot}>
          <VersionSlotContext.Provider value={versionSlot}>
            <SetToolsSlotContext.Provider value={setToolsSlot}>
              <ToolsSlotContext.Provider value={toolsSlot}>{children}</ToolsSlotContext.Provider>
            </SetToolsSlotContext.Provider>
          </VersionSlotContext.Provider>
        </SetVersionSlotContext.Provider>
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

/** The version menu of the header, before the search. */
export function useVersionSlot(): HTMLElement | null {
  return useContext(VersionSlotContext);
}

/** Ref callback for the header's version slot element. */
export function useSetVersionSlot(): (element: HTMLElement | null) => void {
  return useContext(SetVersionSlotContext);
}

/** The reader tools of the header (column switches), after the search. */
export function useToolsSlot(): HTMLElement | null {
  return useContext(ToolsSlotContext);
}

/** Ref callback for the header's tools slot element. */
export function useSetToolsSlot(): (element: HTMLElement | null) => void {
  return useContext(SetToolsSlotContext);
}
