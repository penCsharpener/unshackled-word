import { memo, useEffect, useId, useRef, useState } from "react";
import { Trans, useTranslation } from "react-i18next";
import type { SpeakerLegendEntry } from "@/lib/bible/speakers";
import { Button } from "./Button";
import { Icon } from "./Icon";
import { SpeakerName } from "./SpeakerName";

const CLEAR_BIBLE = "https://github.com/Clear-Bible/speaker-quotations";
const GLYSSEN = "https://github.com/sillsdev/Glyssen";

export interface SpeakerLegendProps {
  entries: readonly SpeakerLegendEntry[];
  status: "loading" | "ready" | "error";
  /** `jesus`: only Jesus is coloured and listed. */
  mode: "all" | "jesus";
  onRetry: () => void;
  /** `line` above the running text; `bar` in the page bar of the book: a button with a popover. */
  variant?: "line" | "bar";
}

const link = (href: string) => (
  // biome-ignore lint/a11y/useAnchorContent: Trans fills the children
  <a href={href} target="_blank" rel="noreferrer" className="text-accent underline" />
);

function useEntryName() {
  const { t } = useTranslation();
  return (entry: SpeakerLegendEntry) =>
    entry.chapter === undefined
      ? entry.name
      : t("bible.speakers.inChapter", { name: entry.name, chapter: entry.chapter });
}

/** The states and, when ready, the names with the attribution that the licence of the data asks for (CC BY 4.0). */
function LegendContent({ entries, status, mode, onRetry }: SpeakerLegendProps) {
  const { t } = useTranslation();
  const nameOf = useEntryName();
  if (status === "error") {
    return (
      <div role="alert" className="speaker-legend flex flex-wrap items-center gap-3">
        <p>{t("bible.speakers.error")}</p>
        <Button variant="secondary" size="sm" onClick={onRetry}>
          {t("bible.retry")}
        </Button>
      </div>
    );
  }
  if (status === "loading") {
    return (
      <p aria-busy="true" role="status" className="speaker-legend text-fg-muted">
        {t("bible.speakers.loading")}
      </p>
    );
  }
  if (entries.length === 0) {
    return (
      <p className="speaker-legend text-fg-muted">
        {t(mode === "jesus" ? "bible.speakers.noJesus" : "bible.speakers.none")}
      </p>
    );
  }
  return (
    <section aria-label={t("bible.speakers.legend")} className="speaker-legend">
      <ul className="flex flex-wrap gap-x-5 gap-y-1">
        {entries.map((e) => (
          <li key={`${e.key}:${e.color}`}>
            <SpeakerName name={nameOf(e)} color={e.color} />
          </li>
        ))}
      </ul>
      <p className="mt-1 text-xs text-fg-muted">
        <Trans
          i18nKey="bible.speakers.source"
          components={{ clear: link(CLEAR_BIBLE), glyssen: link(GLYSSEN) }}
        />
      </p>
    </section>
  );
}

/**
 * The legend of the book view. From `laptop` the names stand in the page bar, cut off by whole names; the button opens a
 * popover upwards with all of them. It never changes the height of the bar.
 */
function BarLegend(props: SpeakerLegendProps) {
  const { entries, status } = props;
  const { t } = useTranslation();
  const nameOf = useEntryName();
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLDivElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const panelId = useId();

  useEffect(() => {
    if (!open) return;
    const onPointer = (event: PointerEvent) => {
      if (!root.current?.contains(event.target as Node)) setOpen(false);
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      // the reader leaves a handled Escape alone
      event.preventDefault();
      setOpen(false);
      trigger.current?.focus();
    };
    document.addEventListener("pointerdown", onPointer);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("pointerdown", onPointer);
      document.removeEventListener("keydown", onKey);
    };
  }, [open]);

  const count = status === "ready" ? new Set(entries.map((e) => e.key)).size : 0;
  const counted = count > 0 ? t("bible.speakers.button", { count }) : t("bible.speakers.menu");
  return (
    <div ref={root} className="speaker-bar">
      {count > 0 && (
        <ul aria-label={t("bible.speakers.legend")} className="speaker-bar-names">
          {entries.map((e) => (
            <li key={`${e.key}:${e.color}`}>
              <SpeakerName name={nameOf(e)} color={e.color} />
            </li>
          ))}
        </ul>
      )}
      <Button
        ref={trigger}
        variant="ghost"
        size="sm"
        className="shrink-0"
        aria-label={status === "error" ? t("bible.speakers.error") : counted}
        aria-busy={status === "loading" || undefined}
        aria-expanded={open}
        aria-controls={open ? panelId : undefined}
        onClick={() => setOpen((value) => !value)}
      >
        {status === "error" && <Icon name="warning" />}
        <span className="md:hidden">{t("bible.speakers.menu")}</span>
        <span className="max-md:hidden">{counted}</span>
      </Button>
      {open && (
        <div id={panelId} className="speaker-popover">
          <LegendContent {...props} />
        </div>
      )}
    </div>
  );
}

/**
 * Who has which colour in the chapters on screen. States: loading, nothing to list, error with retry.
 */
export const SpeakerLegend = memo(function SpeakerLegend(props: SpeakerLegendProps) {
  return props.variant === "bar" ? <BarLegend {...props} /> : <LegendContent {...props} />;
});
