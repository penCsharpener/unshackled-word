import { NOTE_ADD_ICON_PATHS } from "@/lib/notes/icon";

/** Path data of the stroked action icons (24x24 viewBox). */
const ICON_PATHS = {
  pen: ["M12 20h9M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z"],
  bin: ["M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6M10 11v6M14 11v6"],
  check: ["M20 6 9 17l-5-5"],
  close: ["M6 6l12 12M18 6 6 18"],
  previous: ["m15 6-6 6 6 6"],
  minus: ["M5 12h14"],
  plus: ["M12 5v14M5 12h14"],
  next: ["m9 6 6 6-6 6"],
  up: ["m6 15 6-6 6 6"],
  down: ["m6 9 6 6 6-6"],
  columnLeft: ["M4 5h16v14H4zM10 5v14"],
  columnRight: ["M4 5h16v14H4zM14 5v14"],
  target: ["M12 5a7 7 0 1 0 0 14 7 7 0 0 0 0-14ZM12 2v3M12 19v3M2 12h3M19 12h3"],
  link: [
    "M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1",
    "M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1",
  ],
  text: ["M4 7V5h16v2M12 5v14M9 19h6"],
  tree: ["M12 4v5M12 9H6v5M12 9h6v5M6 14v6M18 14v6"],
  similar: ["M8 8h11v11H8zM5 15V5h10"],
  place: [
    "M12 21s7-6.2 7-11.5a7 7 0 0 0-14 0C5 14.8 12 21 12 21Z",
    "M12 7a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5Z",
  ],
  noteAdd: NOTE_ADD_ICON_PATHS,
  warning: ["M12 3 2 20h20L12 3Z", "M12 9v5M12 17h.01"],
} as const;

export type IconName = keyof typeof ICON_PATHS;

/**
 * A small stroked action icon in the current text colour, hidden from assistive tech: the surrounding button
 * carries the name (`aria-label` and `title`).
 */
export function Icon({ name, size = "sm" }: { name: IconName; size?: "sm" | "md" }) {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      className={size === "md" ? "size-5" : "size-4"}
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
