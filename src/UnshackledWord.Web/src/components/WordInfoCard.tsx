import { useTranslation } from "react-i18next";
import { formatMorphology } from "@/lib/bible/morphology";
import type { DefinitionSegment, Morphology } from "@/lib/bible/types";
import { Button } from "./Button";
import { ScriptureText, StrongsLink } from "./ScriptureText";
import { StatusBadge } from "./StatusBadge";

export interface WordInfo {
  original: string;
  lemma?: string;
  strongs?: string;
  morphology?: Morphology;
  /** raw morphology code, used when no decoded morphology is available */
  morphologyCode?: string;
  language?: "greek" | "hebrew" | "aramaic";
  /** English Strong's gloss and (shortened) lexicon text, shown by the stacked hover card only */
  gloss?: string;
  definition?: string;
  definitionSegments?: DefinitionSegment[];
  /** Greek word not in all main editions (roadmap 0025.5f): "nur in TR, Byz" / "fehlt in WH, Treg" */
  editionNote?: string;
  /** Septuagint (roadmap 0028.5f), stacked card: status badge text, e.g. "Vorschlag" */
  badge?: string;
  /** Septuagint, stacked card: muted lines (Rahlfs reference, "Noch nicht bestimmt") */
  notes?: string[];
}

export interface WordInfoCardProps {
  info: WordInfo;
  /** pinned card (Septuagint detail, roadmap 0028.5f): shows a close button */
  onClose?: () => void;
}

/** Original word of the side panel with its data: every source-language item on its own line (a Hebrew word next to Latin text breaks the line direction). */
export function WordInfoCard({ info, onClose }: WordInfoCardProps) {
  const { t } = useTranslation();
  const morphology = info.morphology
    ? formatMorphology(info.morphology, t)
    : (info.morphologyCode ?? "");
  const lang = info.language === "hebrew" ? "he" : info.language === "aramaic" ? "arc" : "grc";
  const showLemma = info.lemma && info.lemma !== info.original;
  const dir = info.language === "hebrew" || info.language === "aramaic" ? "rtl" : "ltr";
  return (
    <div className="rounded-md border border-border bg-surface-muted p-3 shadow-sm">
      <div
        className="flex min-w-0 flex-col items-start gap-1 text-start leading-tight"
        aria-live="off"
      >
        <p
          lang={lang}
          dir={dir}
          className={`w-full font-original text-fg ${dir === "rtl" ? "text-3xl" : "text-2xl"}`}
        >
          {info.original}
        </p>
        {showLemma && (
          <p className="w-full text-base text-fg-muted">
            {t("bible.mapping.headerInfo.lemma")}
            <span
              lang={lang}
              dir={dir}
              className={`block font-original ${dir === "rtl" ? "text-2xl" : "text-xl"}`}
            >
              {info.lemma}
            </span>
          </p>
        )}
        {(info.strongs || morphology) && (
          <p className="w-full text-base text-fg-muted" dir="ltr">
            {info.strongs && <StrongsLink value={info.strongs} />}
            {info.strongs && morphology && " · "}
            {morphology}
          </p>
        )}
        {info.editionNote && <p className="w-full text-base text-fg-muted">{info.editionNote}</p>}
        {info.notes?.map((note) => (
          <p key={note} className="w-full text-base text-fg-muted">
            {note}
          </p>
        ))}
        {info.badge && (
          <p className="w-full">
            <StatusBadge tone="neutral">{info.badge}</StatusBadge>
          </p>
        )}
        {info.gloss && (
          <p lang="en" className="w-full text-lg text-fg">
            {info.gloss}
          </p>
        )}
        {info.definition && (
          <p lang="en" className="w-full text-base text-fg-muted">
            <ScriptureText text={info.definition} segments={info.definitionSegments} />
          </p>
        )}
      </div>
      {onClose && (
        <div className="mt-2 flex justify-end">
          <Button variant="secondary" size="sm" onClick={onClose}>
            {t("bible.wordDetail.close")}
          </Button>
        </div>
      )}
    </div>
  );
}
