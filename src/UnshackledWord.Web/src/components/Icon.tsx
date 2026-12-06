/** Path data of the stroked action icons (24x24 viewBox). */
const ICON_PATHS = {
  pen: ["M12 20h9M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z"],
  bin: ["M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6M10 11v6M14 11v6"],
  check: ["M20 6 9 17l-5-5"],
} as const;

export type IconName = keyof typeof ICON_PATHS;

/**
 * A small stroked action icon in the current text colour, hidden from assistive tech: the surrounding button
 * carries the name (`aria-label` and `title`).
 */
export function Icon({ name }: { name: IconName }) {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      className="size-4"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      {ICON_PATHS[name].map((d) => (
        <path key={d} d={d} />
      ))}
    </svg>
  );
}
