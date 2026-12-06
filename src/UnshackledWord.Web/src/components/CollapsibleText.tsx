import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "./Button";

/** From this many characters or lines a text starts collapsed. */
const LONG_CHARS = 420;
const LONG_LINES = 6;

export interface CollapsibleTextProps {
  /** Plain text; `\n` are line breaks (rendered with `white-space: pre-line`, never as HTML). */
  text: string;
  /** Language of the text (`de`, `en`), for screen readers and hyphenation. */
  lang?: string;
  className?: string;
}

/**
 * Plain text with line breaks; a long text shows its first lines (`line-clamp-5`) and a "mehr anzeigen" button
 * (`aria-expanded`, `aria-controls`) that opens the rest. A short text has no button.
 */
export function CollapsibleText({ text, lang, className = "" }: CollapsibleTextProps) {
  const { t } = useTranslation();
  const id = useId();
  const [open, setOpen] = useState(false);
  const long = text.length > LONG_CHARS || text.split("\n").length > LONG_LINES;
  const collapsed = long && !open;

  return (
    <div className="grid justify-items-start gap-1">
      <p
        id={id}
        lang={lang}
        className={`whitespace-pre-line break-words hyphens-auto ${collapsed ? "line-clamp-5" : ""} ${className}`}
      >
        {text}
      </p>
      {long ? (
        <Button
          variant="ghost"
          size="sm"
          aria-expanded={open}
          aria-controls={id}
          className="text-accent"
          onClick={() => setOpen((value) => !value)}
        >
          {open ? t("collapsibleText.less") : t("collapsibleText.more")}
        </Button>
      ) : null}
    </div>
  );
}
