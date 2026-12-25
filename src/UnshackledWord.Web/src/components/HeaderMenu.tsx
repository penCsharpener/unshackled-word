import {
  Fragment,
  type KeyboardEvent as ReactKeyboardEvent,
  type ReactNode,
  useEffect,
  useRef,
  useState,
} from "react";
import { NavLink } from "react-router";
import { Button } from "./Button";

/** One menu link; `section` starts a new labelled group (separator plus muted heading) when it changes. */
export type HeaderMenuLink = { key: string; to: string; label: string; section?: string };

/**
 * One menu entry that runs an action. `role` defaults to `menuitem`; `menuitemradio` and `menuitemcheckbox` carry
 * `checked`. The menu closes after the action.
 */
export type HeaderMenuAction = {
  key: string;
  label: string;
  onSelect: () => void;
  role?: "menuitem" | "menuitemradio" | "menuitemcheckbox";
  checked?: boolean;
  section?: string;
};

export type HeaderMenuItem = HeaderMenuLink | HeaderMenuAction;

const ENTRY = '[role="menuitem"], [role="menuitemradio"], [role="menuitemcheckbox"]';

function menuEntries(panel: HTMLElement | null): HTMLElement[] {
  return panel ? [...panel.querySelectorAll<HTMLElement>(ENTRY)] : [];
}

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
  /**
   * The popover is a non-modal dialog with the menu entries as a menu inside it: for a `footer` with form fields, which a
   * menu must not hold.
   */
  dialog?: boolean;
  /** Extra classes of the popover, e.g. its width. */
  panelClassName?: string;
};

/**
 * Header trigger button with a popover menu of links and actions; closes on outside click, Escape and selection.
 * Escape returns the focus to the trigger. Arrow keys, Home and End move between the entries; a menu opened from
 * the keyboard puts the focus on the checked entry or the first one.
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
  dialog = false,
  panelClassName = "",
}: HeaderMenuProps) {
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const panelRef = useRef<HTMLDivElement>(null);
  const focusOnOpen = useRef(false);

  useEffect(() => {
    if (!open || !focusOnOpen.current) return;
    focusOnOpen.current = false;
    const entries = menuEntries(panelRef.current);
    (entries.find((e) => e.getAttribute("aria-checked") === "true") ?? entries[0])?.focus();
  }, [open]);

  useEffect(() => {
    if (!open) return;
    const onPointer = (event: PointerEvent) => {
      if (!root.current?.contains(event.target as Node)) setOpen(false);
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      // the menu takes this Esc: a page listening on the window (the reader's open word) leaves it alone
      event.preventDefault();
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
  const onPanelKey = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    const keys = ["ArrowDown", "ArrowUp", "Home", "End"];
    if (!keys.includes(event.key)) return;
    const entries = menuEntries(panelRef.current);
    // a field in the footer keeps its arrow keys, Home and End
    const inEntries = entries.includes(event.target as HTMLElement);
    if (entries.length === 0 || !(inEntries || event.target === panelRef.current)) return;
    event.preventDefault();
    const at = entries.indexOf(document.activeElement as HTMLElement);
    const target =
      event.key === "Home"
        ? 0
        : event.key === "End"
          ? entries.length - 1
          : event.key === "ArrowDown"
            ? (at + 1) % entries.length
            : (at <= 0 ? entries.length : at) - 1;
    entries[target]?.focus();
  };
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
        aria-haspopup={dialog ? "dialog" : "menu"}
        aria-expanded={open}
        onClick={(event) => {
          // detail 0: opened from the keyboard, so the focus moves into the menu
          if (!open && event.detail === 0) focusOnOpen.current = true;
          setOpen((value) => !value);
        }}
        onKeyDown={(event) => {
          if (event.key !== "ArrowDown" || open) return;
          event.preventDefault();
          focusOnOpen.current = true;
          setOpen(true);
        }}
      >
        {trigger}
      </Button>
      {open && (
        // biome-ignore lint/a11y/useAriaPropsSupportedByRole: the role is "menu" or "dialog", both take a name
        // biome-ignore lint/a11y/noStaticElementInteractions: see above; the handler moves the focus between the entries
        <div
          ref={panelRef}
          role={dialog ? "dialog" : "menu"}
          aria-label={label}
          tabIndex={-1}
          onKeyDown={onPanelKey}
          className={`header-menu-panel absolute top-full z-40 mt-2 flex min-w-48 flex-col gap-1 rounded-md border border-border bg-surface p-2 text-sm shadow-lg ${
            align === "start" ? "left-0" : "right-0"
          } ${panelClassName}`}
        >
          {toolbarContent && (
            // biome-ignore lint/a11y/useSemanticElements: a group of menu items inside role="menu", not a form fieldset
            <div role="group" aria-label={toolbarLabel} className="flex items-center gap-1">
              {toolbarContent}
            </div>
          )}
          {heading && <p className="truncate px-2 py-1 text-fg-muted">{heading}</p>}
          {(() => {
            const entries = items.map((item, index) => (
              <Fragment key={item.key}>
                {item.section && item.section !== items[index - 1]?.section && (
                  <p
                    role="presentation"
                    className="mt-1 border-t border-border px-2 pt-2 pb-1 text-xs text-fg-muted"
                  >
                    {item.section}
                  </p>
                )}
                {"to" in item ? (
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
                ) : (
                  <Button
                    variant="ghost"
                    size="sm"
                    role={item.role ?? "menuitem"}
                    aria-checked={
                      item.role && item.role !== "menuitem" ? !!item.checked : undefined
                    }
                    className={`justify-start! gap-2! text-left ${item.checked ? "bg-surface-muted font-medium" : ""}`}
                    onClick={() => {
                      item.onSelect();
                      close();
                    }}
                  >
                    {item.label}
                  </Button>
                )}
              </Fragment>
            ));
            return dialog ? (
              <div role="menu" aria-label={label} className="flex flex-col gap-1">
                {entries}
              </div>
            ) : (
              entries
            );
          })()}
          {footer?.(close)}
        </div>
      )}
    </div>
  );
}
