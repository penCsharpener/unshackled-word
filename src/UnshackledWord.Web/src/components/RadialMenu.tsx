import {
  type KeyboardEvent,
  memo,
  type PointerEvent,
  type Ref,
  type RefObject,
  useCallback,
  useEffect,
  useImperativeHandle,
  useRef,
  useState,
} from "react";
import { ACTION_RING, RING_OUTER, ringSegment, segmentAt } from "@/lib/radial";
import { useRing } from "@/lib/useRing";
import { Button } from "./Button";

export interface RadialMenuItem {
  key: string;
  /** short text in the segment, about 10 characters */
  label: string;
  /** full text: accessible name, and shown in the centre while the item is active */
  description: string;
  /** path data of a stroked icon (24x24 viewBox) */
  icon: string;
  /** stays reachable so that its description can be read, but does nothing */
  disabled?: boolean;
  onSelect: () => void;
}

/** Lets the button that opened the menu pass on a finger that slides without lifting. */
export interface RadialMenuHandle {
  slide: (point: { x: number; y: number }) => void;
  release: () => void;
  cancel: () => void;
}

export interface RadialMenuProps<T extends RadialMenuItem> {
  /** accessible name of the menu */
  label: string;
  /** 3 to 8 items, clockwise from the top */
  items: readonly T[];
  /** the opening button: the ring opens around it, and it gets the focus back */
  anchor: RefObject<HTMLElement | null>;
  /** centre text while no item is active */
  centre: { value: string; text: string };
  closeLabel: string;
  /** opened by keyboard: starts on the first item */
  autoFocusItem?: boolean;
  /** the hovered or focused item changed; undefined = none, also when the menu closes */
  onActiveChange?: (item: T | undefined) => void;
  onClose: () => void;
  ref?: Ref<RadialMenuHandle>;
}

const STEPS: Record<string, number> = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 };

/** Donut menu around a button: hover, tap, slide and release, or arrow keys (roadmap 0038.5f). */
export function RadialMenu<T extends RadialMenuItem>({
  label,
  items,
  anchor,
  centre,
  closeLabel,
  autoFocusItem = false,
  onActiveChange,
  onClose,
  ref,
}: RadialMenuProps<T>) {
  const [active, setActive] = useState<number>();
  const activeRef = useRef<number>(undefined);
  const { overlay, ring, place, close } = useRing(anchor, ACTION_RING, onClose);
  const menu = useRef<HTMLDivElement>(null);
  const latest = useRef({ items, onActiveChange });
  latest.current = { items, onActiveChange };

  const activate = useCallback((index: number | undefined) => {
    if (index === activeRef.current) return;
    activeRef.current = index;
    setActive(index);
    latest.current.onActiveChange?.(index === undefined ? undefined : latest.current.items[index]);
  }, []);
  const focusItem = useCallback((index: number) => {
    menu.current?.querySelectorAll<SVGGElement>("[role=menuitem]")[index]?.focus();
  }, []);
  const run = useCallback(
    (index: number | undefined) => {
      const item = index === undefined ? undefined : latest.current.items[index];
      if (!item || item.disabled) return;
      close();
      item.onSelect();
    },
    [close],
  );
  const indexAt = (point: { x: number; y: number }) =>
    segmentAt(place.current, point, latest.current.items.length);

  useImperativeHandle(ref, () => ({
    slide: (point) => activate(indexAt(point)),
    release: () => run(activeRef.current),
    cancel: () => activate(undefined),
  }));

  useEffect(() => {
    if (autoFocusItem) focusItem(0);
    else menu.current?.focus({ preventScroll: true });
  }, [autoFocusItem, focusItem]);

  // whatever the active item showed on the page ends with the menu
  useEffect(() => () => activate(undefined), [activate]);

  const onKeyDown = (event: KeyboardEvent) => {
    if (event.altKey || event.ctrlKey || event.metaKey) return;
    const { key } = event;
    const count = items.length;
    const step = STEPS[key];
    if (step !== undefined) {
      const from = active ?? (step > 0 ? -1 : count);
      focusItem((from + step + count) % count);
    } else if (key === "Home") focusItem(0);
    else if (key === "End") focusItem(count - 1);
    else if (key === "Enter" || key === " ") run(active);
    else if (key === "Escape" || key === "Tab") close();
    // single letters are shortcuts of the page below
    else if (key.length > 1 && key !== "PageUp" && key !== "PageDown") return;
    event.preventDefault();
  };

  const current = active === undefined ? undefined : items[active];
  return (
    // biome-ignore lint/a11y/noStaticElementInteractions: only follows the pointer; the menu inside has roles and keys
    <div
      ref={overlay}
      className="radial-menu fixed inset-0 z-40"
      onPointerMove={(event: PointerEvent) =>
        activate(indexAt({ x: event.clientX, y: event.clientY }))
      }
      onContextMenu={(event) => event.preventDefault()}
    >
      <div
        aria-hidden="true"
        data-testid="radial-menu-scrim"
        className="absolute inset-0 bg-fg/15"
        onClick={close}
      />
      <div ref={ring} className="radial-menu-ring absolute drop-shadow-lg">
        <div
          ref={menu}
          role="menu"
          aria-label={label}
          tabIndex={-1}
          className="size-full outline-none"
          onKeyDown={onKeyDown}
        >
          <svg
            role="presentation"
            viewBox={`0 0 ${RING_OUTER * 2} ${RING_OUTER * 2}`}
            className="block size-full overflow-visible"
          >
            {items.map((item, index) => (
              <Segment
                key={item.key}
                item={item}
                index={index}
                count={items.length}
                active={index === active}
                onActivate={activate}
                onRun={run}
              />
            ))}
          </svg>
        </div>
        <Button
          variant="inline"
          tabIndex={-1}
          aria-label={closeLabel}
          className="radial-menu-hub"
          onClick={close}
        >
          {current ? (
            <span className="text-sm text-fg">{current.description}</span>
          ) : (
            <>
              <span className="text-lg font-semibold tabular-nums">{centre.value}</span>
              <span className="text-xs text-fg-muted">{centre.text}</span>
            </>
          )}
        </Button>
      </div>
    </div>
  );
}

interface SegmentProps {
  item: RadialMenuItem;
  index: number;
  count: number;
  active: boolean;
  onActivate: (index: number) => void;
  onRun: (index: number) => void;
}

const Segment = memo(function Segment({
  item,
  index,
  count,
  active,
  onActivate,
  onRun,
}: SegmentProps) {
  const { path, centre } = ringSegment(index, count);
  const { disabled } = item;
  const background = !active ? "fill-surface" : disabled ? "fill-surface-muted" : "fill-accent";
  const text = disabled
    ? active
      ? "text-fg"
      : "text-fg-muted opacity-50"
    : active
      ? "text-accent-fg"
      : "text-fg";
  return (
    <g
      role="menuitem"
      tabIndex={-1}
      aria-label={item.description}
      aria-disabled={disabled || undefined}
      className="cursor-pointer outline-none"
      onFocus={() => onActivate(index)}
      onClick={() => onRun(index)}
    >
      <path d={path} className={`${background} stroke-border`} />
      <g className={text}>
        <path
          d={item.icon}
          transform={`translate(${centre.x - 11} ${centre.y - 20}) scale(0.92)`}
          fill="none"
          stroke="currentColor"
          strokeWidth="2"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
        <text
          x={centre.x}
          y={centre.y + 17}
          textAnchor="middle"
          fill="currentColor"
          className="font-sans text-xs"
        >
          {item.label}
        </text>
      </g>
    </g>
  );
});
