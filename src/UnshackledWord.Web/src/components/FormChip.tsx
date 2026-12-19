import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "./Button";

export interface FormChipProps {
  /** Stable id of the form (e.g. `code|form`); handed to `onSelect`. */
  id: string;
  /** The spelling shown (most frequent). */
  form: string;
  /** Number of verses; hidden for added forms. */
  occurrences?: number;
  /** Morphology code, shown in the tip. */
  code?: string;
  /** Other spellings of the same form key, shown in the tip. */
  spellings?: string[];
  /** BCP 47 language of the form (`grc`, `hbo`); picks the original-language font. */
  lang?: string;
  /** LXX-only form: the `LXX` marker. */
  lxx?: boolean;
  /** Tag only proposed (LXX form or added form, the latter with the "KI" marker): grey italic, together with the marker and the tip, never colour alone. */
  proposed?: boolean;
  /** Added by a maintainer, not attested: the `ergänzt` marker, no count. */
  added?: boolean;
  /** German gloss below the form (muted, roadmap 0037.8). */
  gloss?: string;
  /** The gloss is an unconfirmed AI proposal (maintainers only): the "KI" marker beside it. */
  glossProposed?: boolean;
  selected?: boolean;
  /** Makes the chip a toggle button (verse panel, roadmap 0037.4f); without it the chip is plain text. */
  onSelect?: (id: string) => void;
}

const MARKER = "ms-1 rounded-sm border border-border px-1 align-middle text-xs text-fg-muted";

/**
 * One form in a paradigm cell (roadmap 0037.3f): the spelling in the original font, the verse count as a small
 * raised number, markers for LXX-only and added forms, an optional gloss line. Memoised: a table re-renders only the
 * chips whose props change.
 */
export const FormChip = memo(function FormChip({
  id,
  form,
  occurrences,
  code,
  spellings,
  lang,
  lxx = false,
  proposed = false,
  added = false,
  gloss,
  glossProposed = false,
  selected = false,
  onSelect,
}: FormChipProps) {
  const { t } = useTranslation();
  const others = (spellings ?? []).filter((s) => s !== form);
  const tip = [
    code,
    others.length > 0 ? others.join(", ") : null,
    added
      ? t("grammar.paradigm.chip.added")
      : proposed
        ? t("grammar.paradigm.chip.proposed", { count: occurrences ?? 0 })
        : occurrences != null
          ? t("grammar.paradigm.chip.count", { count: occurrences })
          : null,
  ]
    .filter(Boolean)
    .join(" · ");
  const muted = proposed ? "text-fg-muted italic" : "";
  const content = (
    <>
      <span lang={lang} className={`font-original text-lg ${muted}`}>
        {form}
      </span>
      {!added && occurrences != null ? (
        <sup dir="ltr" className="ms-1 text-xs text-fg-muted tabular-nums">
          {occurrences}
        </sup>
      ) : null}
      {lxx ? <span className={MARKER}>{t("grammar.paradigm.chip.lxx")}</span> : null}
      {added ? <span className={MARKER}>{t("grammar.paradigm.chip.addedMarker")}</span> : null}
      {added && proposed ? (
        <span className={MARKER} title={t("grammar.paradigm.chip.aiAddedTip")}>
          {t("grammar.paradigm.chip.aiGloss")}
        </span>
      ) : null}
      {gloss ? (
        <span className="block text-xs text-fg-muted">
          {gloss}
          {glossProposed ? (
            <span className={MARKER} title={t("grammar.paradigm.chip.aiGlossTip")}>
              {t("grammar.paradigm.chip.aiGloss")}
            </span>
          ) : null}
        </span>
      ) : null}
    </>
  );
  if (!onSelect) {
    return (
      <span title={tip} data-form-id={id} className="block px-0.5 py-0.5">
        {content}
      </span>
    );
  }
  return (
    <Button
      variant="inline"
      title={tip}
      data-form-id={id}
      aria-pressed={selected}
      onClick={() => onSelect(id)}
      className="block w-full py-0.5 text-start hover:bg-surface-muted aria-pressed:bg-mark-same"
    >
      {content}
    </Button>
  );
});
