import { memo } from "react";
import { Trans, useTranslation } from "react-i18next";
import type { SpeakerLegendEntry } from "@/lib/bible/speakers";
import { Button } from "./Button";
import { SpeakerName } from "./SpeakerName";

const CLEAR_BIBLE = "https://github.com/Clear-Bible/speaker-quotations";
const GLYSSEN = "https://github.com/sillsdev/Glyssen";

export interface SpeakerLegendProps {
  entries: readonly SpeakerLegendEntry[];
  status: "loading" | "ready" | "error";
  /** `jesus`: only Jesus is coloured and listed. */
  mode: "all" | "jesus";
  onRetry: () => void;
}

const link = (href: string) => (
  // biome-ignore lint/a11y/useAnchorContent: Trans fills the children
  <a href={href} target="_blank" rel="noreferrer" className="text-accent underline" />
);

/**
 * Who has which colour in the chapter, with the attribution that the licence of the data asks for (CC BY 4.0). States:
 * loading, nothing to list, error with retry.
 */
export const SpeakerLegend = memo(function SpeakerLegend({
  entries,
  status,
  mode,
  onRetry,
}: SpeakerLegendProps) {
  const { t } = useTranslation();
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
          <li key={e.key}>
            <SpeakerName name={e.name} color={e.color} />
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
});
