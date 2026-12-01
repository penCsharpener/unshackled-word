import { Fragment, type ReactNode, useEffect, useRef, useState } from "react";
import { NavLink } from "react-router";
import { Button } from "./Button";

/** One menu link; `section` starts a new labelled group (separator plus muted heading) when it changes. */
export type HeaderMenuItem = { key: string; to: string; label: string; section?: string };

type HeaderMenuProps = {
  /** Content of the trigger button (icon or initial). */
  trigger: ReactNode;
  /** Accessible name of the trigger button. */
  label: string;
  /** Hover tip of the trigger; defaults to `label`. */
  triggerTitle?: string;
  items: HeaderMenuItem[];
  /** Muted line above the items (e.g. the e-mail address). */
  heading?: string;
  /** Row of compact controls (icon buttons) at the top of the menu; `close` closes the menu. */
  toolbar?: (close: () => void) => ReactNode;
  /** Label of the toolbar group. */
  toolbarLabel?: string;
  /** Extra menu content below the items; `close` closes the menu. */
  footer?: (close: () => void) => ReactNode;
  /** Edge of the trigger the menu lines up with: `end` for the right side of the header, `start` for the left. */
  align?: "start" | "end";
  triggerVariant?: "primary" | "secondary" | "ghost";
  triggerClassName?: string;
};

/**
 * Header trigger button with a popover menu of links; closes on outside click, Escape and selection.
 * Escape returns the focus to the trigger.
 */
export function HeaderMenu({
  trigger,
  label,
  triggerTitle,
  items,
  heading,
  toolbar,
  toolbarLabel,
  footer,
  align = "end",
  triggerVariant = "ghost",
  triggerClassName,
}: HeaderMenuProps) {
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    if (!open) return;
    const onPointer = (event: PointerEvent) => {
      if (!root.current?.contains(event.target as Node)) setOpen(false);
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      setOpen(false);
      triggerRef.current?.focus();
    };
    document.addEventListener("pointerdown", onPointer);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("pointerdown", onPointer);
      document.removeEventListener("keydown", onKey);
    };
  }, [open]);

  const close = () => setOpen(false);
  const toolbarContent = toolbar?.(close);

  return (
    <div ref={root} className="relative">
      <Button
        ref={triggerRef}
        variant={triggerVariant}
        size="sm"
        className={triggerClassName}
        aria-label={label}
        title={triggerTitle ?? label}
        aria-haspopup="menu"
        aria-expanded={open}
        onClick={() => setOpen((value) => !value)}
      >
        {trigger}
      </Button>
      {open && (
        <div
          role="menu"
          aria-label={label}
          className={`header-menu-panel absolute top-full z-40 mt-2 flex min-w-48 flex-col gap-1 rounded-md border border-border bg-surface p-2 text-sm shadow-lg ${
            align === "start" ? "left-0" : "right-0"
          }`}
        >
          {toolbarContent && (
            // biome-ignore lint/a11y/useSemanticElements: a group of menu items inside role="menu", not a form fieldset
            <div role="group" aria-label={toolbarLabel} className="flex items-center gap-1">
              {toolbarContent}
            </div>
          )}
          {heading && <p className="truncate px-2 py-1 text-fg-muted">{heading}</p>}
          {items.map((item, index) => (
            <Fragment key={item.key}>
              {item.section && item.section !== items[index - 1]?.section && (
                <p
                  role="presentation"
                  className="mt-1 border-t border-border px-2 pt-2 pb-1 text-xs text-fg-muted"
                >
                  {item.section}
                </p>
              )}
              <NavLink
                role="menuitem"
                to={item.to}
                className={({ isActive }) =>
                  `rounded-md px-2 py-1 hover:bg-surface-muted ${isActive ? "bg-surface-muted font-medium" : ""}`
                }
                onClick={close}
              >
                {item.label}
              </NavLink>
            </Fragment>
          ))}
          {footer?.(close)}
        </div>
      )}
    </div>
  );
}
