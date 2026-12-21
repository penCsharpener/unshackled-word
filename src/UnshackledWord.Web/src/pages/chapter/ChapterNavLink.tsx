import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { buttonClasses } from "@/components/Button";
import { chapterPath } from "@/lib/bible/books";
import type { ChapterRef } from "@/lib/bible/types";

export interface ChapterNavLinkProps {
  /** chapter to go to; null = none (first / last chapter), a disabled arrow */
  target: ChapterRef | null;
  direction: "previous" | "next";
  /** e.g. "Psalmen 24", the accessible name and, with `withLabel`, the visible text */
  label?: string;
  withLabel?: boolean;
  /** extra classes, e.g. `lg:hidden` where the header carries the arrows */
  className?: string;
}

/** Arrow link to the previous or next chapter (sticky head without label, page footer with label). */
export function ChapterNavLink({
  target,
  direction,
  label = "",
  withLabel = false,
  className = "",
}: ChapterNavLinkProps) {
  const { t } = useTranslation();
  const arrow = direction === "previous" ? "‹" : "›";
  if (!target) {
    return (
      <span
        aria-disabled="true"
        className={`${buttonClasses({ variant: "ghost", size: "md" })} opacity-50 ${className}`}
      >
        <span aria-hidden="true" className="text-4xl leading-none">
          {arrow}
        </span>
        <span className="sr-only">
          {t(direction === "previous" ? "bible.chapter.noPrevious" : "bible.chapter.noNext")}
        </span>
      </span>
    );
  }
  return (
    <Link
      to={chapterPath(target)}
      aria-label={t(`bible.chapter.${direction}`, { reference: label })}
      className={`${buttonClasses({ variant: "ghost", size: "md" })} ${className}`}
    >
      {direction === "next" && withLabel && label}
      <span aria-hidden="true" className="text-4xl leading-none">
        {arrow}
      </span>
      {direction === "previous" && withLabel && label}
    </Link>
  );
}
