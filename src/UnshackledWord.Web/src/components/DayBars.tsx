import { type KeyboardEvent, memo, useMemo, useState } from "react";

export interface DayBar {
  /** Unique key of the day, e.g. its date. */
  key: string;
  value: number;
  /** Day and value in words, e.g. "10. März: 22 Verse". */
  tip: string;
}

export interface DayBarsProps {
  /** Name of the measure, shown above the bars. */
  label: string;
  /** Days, oldest first. The highest value fills the height: every row has its own scale. */
  days: readonly DayBar[];
  tone: "read" | "accent";
}

const TONES = { read: "fill-read", accent: "fill-accent" } as const;
/** A day with little still differs from a day with nothing. */
const MIN_BAR_PERCENT = 4;

/** Edge of the bar the tip is aligned to, so that it stays inside the row. */
const TIP_SIDES = {
  start: "left-0",
  middle: "left-1/2 -translate-x-1/2",
  end: "right-0",
} as const;

interface BarProps {
  index: number;
  percent: number;
  tone: DayBarsProps["tone"];
  /** Set while the day is the one looked at. */
  tip: string | undefined;
  tipSide: keyof typeof TIP_SIDES;
  onPoint: (index: number) => void;
}

/** One day; memoized, so moving on re-renders only the day left and the day entered. */
const Bar = memo(function Bar({ index, percent, tone, tip, tipSide, onPoint }: BarProps) {
  return (
    <span
      data-day={index}
      onPointerEnter={() => onPoint(index)}
      className={`relative h-full min-w-0 flex-1 ${tip === undefined ? "" : "bg-surface-muted"}`}
    >
      <svg aria-hidden="true" className="mx-auto block h-full w-full max-w-6">
        {percent > 0 && (
          <rect
            y={`${100 - percent}%`}
            width="100%"
            height={`${percent}%`}
            rx="2"
            className={TONES[tone]}
          />
        )}
      </svg>
      {tip !== undefined && (
        <span
          className={`pointer-events-none absolute bottom-full z-10 mb-1 rounded-sm bg-fg px-2 py-1 text-xs whitespace-nowrap text-bg ${TIP_SIDES[tipSide]}`}
        >
          {tip}
        </span>
      )}
    </span>
  );
});

/**
 * Small bars of one measure per day (roadmap 0046.5f). The row is one tab stop: the arrow keys, Home and End move from
 * day to day like on a slider, a screen reader hears the tip of the day; hover and tap show the same tip.
 */
export function DayBars({ label, days, tone }: DayBarsProps) {
  const last = days.length - 1;
  // undefined = the last day, also when the days change
  const [cursor, setCursor] = useState<number>();
  const [focused, setFocused] = useState(false);
  const [hovered, setHovered] = useState<number>();

  const percents = useMemo(() => {
    const max = Math.max(0, ...days.map((day) => day.value));
    return days.map(({ value }) =>
      value > 0 ? Math.max((value / max) * 100, MIN_BAR_PERCENT) : 0,
    );
  }, [days]);

  if (last < 0) return null;
  const current = Math.min(cursor ?? last, last);
  const shown = hovered ?? (focused ? current : undefined);

  function onKeyDown(event: KeyboardEvent) {
    if (event.altKey || event.ctrlKey || event.metaKey) return;
    if (event.key === "Escape") {
      setHovered(undefined);
      setFocused(false);
      return;
    }
    const target = {
      ArrowLeft: current - 1,
      ArrowDown: current - 1,
      ArrowRight: current + 1,
      ArrowUp: current + 1,
      Home: 0,
      End: last,
    }[event.key];
    if (target === undefined) return;
    event.preventDefault();
    setCursor(Math.max(0, Math.min(last, target)));
    setHovered(undefined);
    setFocused(true);
  }

  return (
    <div className="flex min-w-0 flex-col gap-1">
      <span aria-hidden="true">{label}</span>
      <div
        role="slider"
        tabIndex={0}
        aria-label={label}
        aria-readonly="true"
        aria-valuemin={1}
        aria-valuemax={days.length}
        aria-valuenow={current + 1}
        aria-valuetext={days[current]?.tip}
        onKeyDown={onKeyDown}
        onFocus={() => setFocused(true)}
        onBlur={() => setFocused(false)}
        // a tap focuses the row, so its tip stays after the finger is gone
        onPointerDown={() => hovered !== undefined && setCursor(hovered)}
        onPointerLeave={() => setHovered(undefined)}
        className="flex h-14 items-end gap-0.5 border-b border-border"
      >
        {days.map((day, index) => (
          <Bar
            key={day.key}
            index={index}
            percent={percents[index] ?? 0}
            tone={tone}
            tip={index === shown ? day.tip : undefined}
            tipSide={index * 3 < last ? "start" : index * 3 > last * 2 ? "end" : "middle"}
            onPoint={setHovered}
          />
        ))}
      </div>
    </div>
  );
}
