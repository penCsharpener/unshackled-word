import { memo, type ReactNode, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import {
  type BookText,
  setBookText,
  shownBookText,
  useBookTextChoice,
} from "@/lib/bible/bookSettings";
import { type BookZoom, MAX_ZOOM, stepZoom } from "@/lib/bible/bookZoom";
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
  /** At the left, e.g. the speaker legend; the navigation stays centred and the bar keeps its height. */
  start?: ReactNode;
  /** Texts to choose from (roadmap 0042); the choice is stored by the switch itself. On a phone it is in `ReaderViewMenu`. */
  texts?: readonly BookText[];
  /** Zoom of the book view: its buttons stand beside the navigation. */
  zoom?: BookZoom;
}

/** Smaller, the percentage (click: 100 %), larger. The only part that renders when the zoom changes. */
function ZoomButtons({ zoom }: { zoom: BookZoom }) {
  const { t } = useTranslation();
  const value = useSyncExternalStore(zoom.subscribe, zoom.get);
  const percent = Math.round(value * 100);
  return (
    <div className="book-bar-zoom">
      <Button
        variant="ghost"
        size="sm"
        aria-label={t("bible.book.zoomOut")}
        title={t("bible.book.zoomOut")}
        disabled={value <= 1}
        onClick={() => zoom.set(stepZoom(value, -1))}
      >
        <Icon name="minus" size="md" />
      </Button>
      <Button
        variant="ghost"
        size="sm"
        className="book-bar-percent"
        aria-label={t("bible.book.zoomReset", { percent })}
        title={t("bible.book.zoomReset", { percent })}
        onClick={() => zoom.set(1)}
      >
        {percent} %
      </Button>
      <Button
        variant="ghost"
        size="sm"
        aria-label={t("bible.book.zoomIn")}
        title={t("bible.book.zoomIn")}
        disabled={value >= MAX_ZOOM}
        onClick={() => zoom.set(stepZoom(value, 1))}
      >
        <Icon name="plus" size="md" />
      </Button>
    </div>
  );
}

/** What the narrow bar writes on the buttons; the full names are their accessible names and tips. */
const shortText = (text: BookText, hebrew: boolean) =>
  text === "de" ? "De" : text === "lxx" ? "LXX" : hebrew ? "א" : "α";

/** Which text the pages show. Reads and stores `uw.book.text` itself; a choice the open book does not have stays stored. */
function TextSwitch({ texts }: { texts: readonly BookText[] }) {
  const { t } = useTranslation();
  const shown = shownBookText(useBookTextChoice(), texts);
  // the LXX is offered in the Old Testament only
  const hebrew = texts.includes("lxx");
  return (
    <fieldset className="book-bar-text">
      <legend className="sr-only">{t("bible.book.text.label")}</legend>
      {texts.map((text) => (
        <Button
          key={text}
          variant="secondary"
          size="sm"
          aria-label={t(`bible.book.text.${text}`)}
          title={`${t(`bible.book.text.${text}`)} (${t("bible.book.text.hint")})`}
          aria-pressed={shown === text}
          onClick={() => {
            if (text !== shown) setBookText(text);
          }}
        >
          <span className={text === "original" ? "font-original text-xl leading-none" : undefined}>
            {shortText(text, hebrew)}
          </span>
        </Button>
      ))}
    </fieldset>
  );
}

/** Bar below the book: turn back, position, turn forward. */
export const BookPageBar = memo(function BookPageBar({
  label,
  canPrevious,
  canNext,
  onTurn,
  recordHref,
  start,
  texts,
  zoom,
}: BookPageBarProps) {
  const { t } = useTranslation();
  return (
    <nav
      aria-label={t("bible.book.pageBar")}
      className="book-bar"
      data-start={start ? "" : undefined}
      data-texts={texts ? "" : undefined}
    >
      {(start || texts) && (
        <div className="book-bar-start">
          {texts && <TextSwitch texts={texts} />}
          {start && <div className="book-bar-legend">{start}</div>}
        </div>
      )}
      <div className="book-bar-turn">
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
        <span aria-live="polite" className="book-bar-label">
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
        {zoom && <ZoomButtons zoom={zoom} />}
        {recordHref && (
          <Link
            to={recordHref}
            aria-label={t("printPage.title")}
            title={t("printPage.title")}
            className={buttonClasses({ variant: "ghost", size: "sm" })}
          >
            <Icon name="pen" size="md" />
            <span className="book-bar-record max-md:hidden">{t("printPage.title")}</span>
          </Link>
        )}
      </div>
    </nav>
  );
});
