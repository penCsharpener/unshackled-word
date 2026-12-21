import type { ReactNode } from "react";
import { createPortal } from "react-dom";
import { useToolsSlot, useVersionSlot } from "@/lib/pickerSlot";

export interface HeaderSlotProps {
  /** `version`: before the search; `tools`: after it, from 64rem only (the column switches). */
  slot: "version" | "tools";
  children: ReactNode;
}

/**
 * Renders its children into one of the header's slots (`AppShell`). Without a header (tests, other layouts) it
 * renders them in place.
 */
export function HeaderSlot({ slot, children }: HeaderSlotProps) {
  const version = useVersionSlot();
  const tools = useToolsSlot();
  const target = slot === "version" ? version : tools;
  return target ? createPortal(children, target) : children;
}
