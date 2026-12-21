import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { buttonClasses } from "./Button";

export interface ChapterEndNavProps {
  /** Neighbouring chapters: path and name (e.g. "Philipper 3"); absent at the ends of the Bible. */
  previous?: { path: string; label: string };
  next?: { path: string; label: string };
}

const LINK = `${buttonClasses({ variant: "secondary", size: "md" })} min-h-12 min-w-0 flex-1 basis-0 justify-between! text-base`;

/** Two wide links after the last verse, each naming its target ("Zurück: Philipper 3", "Weiter: Kolosser 1"). */
export function ChapterEndNav({ previous, next }: ChapterEndNavProps) {
  const { t } = useTranslation();
  return (
    <nav aria-label={t("bible.chapter.endNav")} className="mt-8 flex gap-2 font-sans">
      {previous ? (
        <Link to={previous.path} className={LINK}>
          <span aria-hidden="true" className="text-2xl leading-none">
            ‹
          </span>
          <span className="min-w-0 flex-1 text-left">
            {t("bible.chapter.endPrevious", { reference: previous.label })}
          </span>
        </Link>
      ) : (
        <span aria-hidden="true" className="flex-1 basis-0" />
      )}
      {next ? (
        <Link to={next.path} className={LINK}>
          <span className="min-w-0 flex-1 text-right">
            {t("bible.chapter.endNext", { reference: next.label })}
          </span>
          <span aria-hidden="true" className="text-2xl leading-none">
            ›
          </span>
        </Link>
      ) : (
        <span aria-hidden="true" className="flex-1 basis-0" />
      )}
    </nav>
  );
}
