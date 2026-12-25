import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button, buttonClasses } from "./Button";
import { Icon } from "./Icon";

export interface BookPageBarProps {
  /** Where the reader is, e.g. "Seite 3, links"; empty while loading. Announced on change. */
  label: string;
  canPrevious: boolean;
  canNext: boolean;
  onTurn: (step: -1 | 1) => void;
  /** Where the shown printed page is recorded (roadmap 0040.10f); absent: no link. */
  recordHref?: string;
}

/** Bar below the book: turn back, position, turn forward. */
export const BookPageBar = memo(function BookPageBar({
  label,
  canPrevious,
  canNext,
  onTurn,
  recordHref,
}: BookPageBarProps) {
  const { t } = useTranslation();
  return (
    <nav aria-label={t("bible.book.pageBar")} className="book-bar">
      <Button
        variant="ghost"
        size="sm"
        aria-label={t("bible.book.previous")}
        title={t("bible.book.previous")}
        disabled={!canPrevious}
        onClick={() => onTurn(-1)}
      >
        <Icon name="previous" size="md" />
      </Button>
      <span aria-live="polite" className="min-w-32 text-center">
        {label}
      </span>
      <Button
        variant="ghost"
        size="sm"
        aria-label={t("bible.book.next")}
        title={t("bible.book.next")}
        disabled={!canNext}
        onClick={() => onTurn(1)}
      >
        <Icon name="next" size="md" />
      </Button>
      {recordHref && (
        <Link
          to={recordHref}
          aria-label={t("printPage.title")}
          title={t("printPage.title")}
          className={buttonClasses({ variant: "ghost", size: "sm" })}
        >
          <Icon name="pen" size="md" />
          <span className="max-md:hidden">{t("printPage.title")}</span>
        </Link>
      )}
    </nav>
  );
});
