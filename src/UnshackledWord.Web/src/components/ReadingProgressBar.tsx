export interface ReadingProgressBarProps {
  read: number;
  total: number;
  /** visible text, e.g. "5 von 36 Versen gelesen" */
  label: string;
  /** extra classes of the text, e.g. a fixed width so the bars of a list line up */
  labelClassName?: string;
}

/** Text plus a thin bar of the read share (roadmap 0038); the text carries the information, the bar is decoration. */
export function ReadingProgressBar({
  read,
  total,
  label,
  labelClassName = "",
}: ReadingProgressBarProps) {
  const percent = total > 0 ? Math.min(100, (read / total) * 100) : 0;
  return (
    <div className="flex flex-wrap items-center gap-x-3 gap-y-2 font-sans text-sm text-fg-muted tabular-nums">
      <span className={labelClassName}>{label}</span>
      <svg aria-hidden="true" className="h-1 w-0 min-w-12 flex-1 overflow-hidden rounded-full">
        <rect width="100%" height="100%" className="fill-chart-empty" />
        <rect width={`${percent}%`} height="100%" className="fill-read" />
      </svg>
    </div>
  );
}
