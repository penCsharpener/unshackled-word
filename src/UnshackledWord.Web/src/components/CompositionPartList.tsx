import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { originalTextAttributes } from "@/lib/bible/strongsStats";
import type { OriginalLanguage } from "@/lib/bible/types";
import type { CompositionPartView } from "@/lib/composition/review";
import { StatusBadge } from "./StatusBadge";

function OriginalText({ language, children }: { language: OriginalLanguage; children: ReactNode }) {
  const { lang, dir } = originalTextAttributes(language);
  return (
    <span lang={lang} dir={dir} className="font-original">
      {children}
    </span>
  );
}

/** Language of a component: the Strong's prefix decides, a form-only part has the word's own language. */
function componentLanguage(
  part: CompositionPartView,
  wordLanguage: OriginalLanguage,
): OriginalLanguage {
  if (part.strongs?.startsWith("G")) return "greek";
  if (part.strongs?.startsWith("H")) return wordLanguage === "greek" ? "hebrew" : wordLanguage;
  return wordLanguage;
}

function useKindLabel() {
  const { t } = useTranslation();
  return (part: CompositionPartView) => {
    const kind = t(`bible.strongs.composedOf.kind.${part.kind}`);
    return part.hedged ? t("bible.strongs.composedOf.hedged", { kind }) : kind;
  };
}

/** Strong's number and lemma (or the form of a form-only part), linked to the component's Strong's page when there is a key. */
function PartWord({ part, language }: { part: CompositionPartView; language: OriginalLanguage }) {
  const original = part.lemma ?? part.form;
  const text = original ? (
    <OriginalText language={componentLanguage(part, language)}>{original}</OriginalText>
  ) : null;
  if (part.strongs) {
    return (
      <Link
        to={`/bible/strongs/${encodeURIComponent(part.strongs)}`}
        className="text-accent underline"
      >
        <span className="font-medium">{part.strongs}</span>
        {text ? <> {text}</> : null}
      </Link>
    );
  }
  return text ? <span className="font-medium">{text}</span> : null;
}

/**
 * One part of "Gebildet aus": kind label, Strong's number and lemma as a link to its Strong's page (a form-only
 * part such as ἀ- has no link and no count), transliteration, gloss, "KI" for AI rows and the count line, which
 * moves to its own line on narrow screens and is right-aligned from the wide layout on.
 */
function PartRow({ part, language }: { part: CompositionPartView; language: OriginalLanguage }) {
  const { t } = useTranslation();
  const kindLabel = useKindLabel();
  const counted = part.strongs && part.occurrenceCount !== undefined;
  return (
    <li
      className="grid gap-1 py-2 @3xl:flex @3xl:items-baseline @3xl:justify-between @3xl:gap-4"
      data-testid="composed-of-item"
    >
      <span className="flex flex-wrap items-baseline gap-x-2 gap-y-1">
        <span className="text-sm text-fg-muted">{kindLabel(part)}</span>
        {part.source === "ai" ? (
          <StatusBadge tone="info">{t("bible.strongs.composedOf.ai")}</StatusBadge>
        ) : null}
        <PartWord part={part} language={language} />
        {part.transliteration ? <i>{part.transliteration}</i> : null}
        {part.gloss ? (
          <span className="text-fg-muted">
            – <span lang="en">{part.gloss}</span>
          </span>
        ) : null}
      </span>
      {counted ? (
        <span className="text-sm text-fg-muted @3xl:shrink-0 @3xl:text-right">
          {t("bible.strongs.composedOf.count", {
            count: part.occurrenceCount,
            verses: part.verseCount ?? 0,
          })}
        </span>
      ) : null}
    </li>
  );
}

export interface CompositionPartListProps {
  parts: readonly CompositionPartView[];
  /** Language of the word the parts form. */
  language: OriginalLanguage;
  /** `list`: one row per part (Strong's page); `inline`: one line "Vorsilbe ἐπί G1909 + Stamm …" without counts (review). */
  variant?: "list" | "inline";
}

/** The parts of a word in position order, as a list or as one line (roadmap 0034.7f, shared since 0034.13f). */
export function CompositionPartList({
  parts,
  language,
  variant = "list",
}: CompositionPartListProps) {
  const kindLabel = useKindLabel();
  const sorted = [...parts].sort((a, b) => a.position - b.position);
  const key = (part: CompositionPartView) => `${part.position}-${part.strongs ?? part.form ?? ""}`;
  if (variant === "inline") {
    return (
      <span
        className="inline-flex flex-wrap items-baseline gap-x-1"
        data-testid="composed-of-inline"
      >
        {sorted.map((part, i) => (
          <span key={key(part)} className="inline-flex flex-wrap items-baseline gap-x-1">
            {i > 0 ? <span className="text-fg-muted">+</span> : null}
            <span className="text-sm text-fg-muted">{kindLabel(part)}</span>
            <PartWord part={part} language={language} />
          </span>
        ))}
      </span>
    );
  }
  return (
    <ol className="divide-y divide-border" data-testid="composed-of">
      {sorted.map((part) => (
        <PartRow key={key(part)} part={part} language={language} />
      ))}
    </ol>
  );
}
