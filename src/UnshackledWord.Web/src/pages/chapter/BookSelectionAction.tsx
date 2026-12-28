import { useLayoutEffect, useRef } from "react";
import { NoteSelectionAction, type NoteSelectionActionProps } from "./NoteSelectionAction";

/** `NoteSelectionAction` on a page: moved back inside the book area where it would stick out. */
export function BookSelectionAction(props: NoteSelectionActionProps) {
  const ref = useRef<HTMLSpanElement>(null);
  // after every render: the popup is wider once a drag ends, and with "Farbe" beside "Notiz"
  useLayoutEffect(() => {
    const element = ref.current;
    const popup = element?.querySelector<HTMLElement>("[data-note-selection] > span");
    const area = element?.closest(".book-area")?.getBoundingClientRect();
    if (!element || !popup || !area) return;
    element.style.setProperty("--book-shift", "0px");
    const box = popup.getBoundingClientRect();
    const over = Math.min(0, area.right - box.right);
    const shift = Math.max(over, area.left - box.left);
    element.style.setProperty("--book-shift", `${shift}px`);
  });
  return (
    <span ref={ref} className="book-selection">
      <NoteSelectionAction {...props} />
    </span>
  );
}
