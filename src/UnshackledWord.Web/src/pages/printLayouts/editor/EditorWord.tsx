import { memo } from "react";
import { Button } from "@/components/Button";

export interface EditorWordProps {
  wordKey: number;
  text: string;
  /** What begins with this word, ready to show; empty for an ordinary word. */
  mark: string;
  /** The mark is only computed: dashed. */
  estimated: boolean;
  /** Not on this page. */
  outside: boolean;
  /** The one word in the tab order. */
  current: boolean;
  /** The server refused this word. */
  refused: boolean;
}

/** One word of the text to click on; clicks are handled by the text around it. */
export const EditorWord = memo(function EditorWord({
  wordKey,
  text,
  mark,
  estimated,
  outside,
  current,
  refused,
}: EditorWordProps) {
  return (
    <Button
      variant="inline"
      data-word={wordKey}
      tabIndex={current ? 0 : -1}
      aria-label={mark ? `${text} – ${mark}` : undefined}
      aria-invalid={refused || undefined}
      className={`hover:bg-mark-passage ${outside ? "text-fg-muted" : ""} ${
        refused ? "outline-2 outline-accent" : ""
      }`}
    >
      {mark && (
        <span
          aria-hidden="true"
          className={`mr-1 rounded-sm px-1 font-sans text-xs font-semibold text-fg ${
            estimated ? "border border-dashed border-fg-muted" : "bg-mark-linked"
          }`}
        >
          {mark}
        </span>
      )}
      {text}
    </Button>
  );
});
