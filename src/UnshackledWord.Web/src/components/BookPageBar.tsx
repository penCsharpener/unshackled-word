import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "./Button";
import { Icon } from "./Icon";

export interface BookPageBarProps {
  /** Where the reader is, e.g. "Seite 3, links"; empty while loading. Announced on change. */
  label: string;
  canPrevious: boolean;
  canNext: boolean;
  onTurn: (step: -1 | 1) => void;
}

/** Bar below the book: turn back, position, turn forward. */
export const BookPageBar = memo(function BookPageBar({
  label,
  canPrevious,
  canNext,
  onTurn,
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
    </nav>
  );
});
