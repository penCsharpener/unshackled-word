import { Fragment, memo, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { StatusBadge } from "@/components/StatusBadge";
import type {
  LxxReviewHebrewWord,
  LxxReviewWord,
  WordDraft,
  WordDraftError,
} from "@/lib/maintainer/lxxReview";
import { useMediaQuery } from "@/lib/useMediaQuery";
import { WordEditor, WordEditorRow } from "./WordEditorRow";
import { type FieldView, viewWord } from "./wordView";

export interface WordTableProps {
  words: LxxReviewWord[];
  hebrew: LxxReviewHebrewWord[];
  drafts: ReadonlyMap<number, WordDraft> | undefined;
  errors: ReadonlyMap<number, WordDraftError[]>;
  activeWordId: number | undefined;
  /** Editor row open under the active word. */
  editing: boolean;
  onActivate: (lxxWordId: number) => void;
  /** The mouse is over a word row (`undefined` when it leaves): the unit underlines its linked Hebrew and German words. */
  onHoverWord?: (lxxWordId: number | undefined) => void;
  onChange: (lxxWordId: number, patch: Partial<WordDraft>) => void;
  onMorphologyValidity: (lxxWordId: number, code: string, valid: boolean | undefined) => void;
  onResetWord: (lxxWordId: number) => void;
  queryRef?: React.Ref<HTMLInputElement>;
  codeRef?: React.Ref<HTMLInputElement>;
}

const NO_ERRORS: WordDraftError[] = [];
const NO_DRAFTS: ReadonlyMap<number, WordDraft> = new Map();

const COLUMNS = [
  "position",
  "greek",
  "lemma",
  "strongs",
  "morphology",
  "hebrew",
  "confidence",
  "source",
] as const;

/** A tag field: the value with the "changed" mark and the stored value struck through when the AI differs. */
function FieldText({ field, original = false }: { field: FieldView; original?: boolean }) {
  const { t } = useTranslation();
  return (
    <span
      className={`inline-flex flex-col rounded-sm px-1 ${field.changed ? "bg-mark-same" : ""} ${field.invalid ? "border border-accent" : ""} ${original ? "original-text" : ""}`}
      aria-invalid={field.invalid || undefined}
    >
      <span>{field.value}</span>
      {field.stored ? <s className="text-xs text-fg-muted">{field.stored}</s> : null}
      {field.changed ? <span className="sr-only">{t("lxxReview.badge.changed")}</span> : null}
    </span>
  );
}

function HebrewCell({ view }: { view: ReturnType<typeof viewWord> }) {
  return (
    <span className={`rounded-sm px-1 ${view.hebrewChanged ? "bg-mark-same" : ""}`}>
      {view.hebrew.map((h) => (
        <span key={h.id} className="mr-1">
          {h.number}{" "}
          <span lang="he" className="original-text">
            {h.text}
          </span>
        </span>
      ))}
      {view.hebrewChanged ? <ChangedMark /> : null}
    </span>
  );
}

/** The stored confirmed links lead elsewhere than MACULA's (roadmap 0043.7f); names MACULA's word, offers no way to take it over. */
function MaculaDifference({
  word,
  hebrewById,
}: {
  word: LxxReviewWord;
  hebrewById: ReadonlyMap<number, LxxReviewHebrewWord>;
}) {
  const { t } = useTranslation();
  if (!word.differsFromMacula) return null;
  const hebrew = (word.maculaHebrewWordIds ?? [])
    .filter((id) => !word.hebrewWordIds.includes(id))
    .map((id) => hebrewById.get(id)?.text)
    .filter((text) => text !== undefined)
    .join(" ");
  return (
    <StatusBadge
      tone="neutral"
      title={hebrew ? t("lxxReview.macula.tip", { hebrew }) : t("lxxReview.macula.tipElsewhere")}
    >
      {t("lxxReview.badge.maculaDiffers")}
    </StatusBadge>
  );
}

function ChangedMark() {
  const { t } = useTranslation();
  return <span className="sr-only">{t("lxxReview.badge.changed")}</span>;
}

function Confidence({ word }: { word: LxxReviewWord }) {
  const { t } = useTranslation();
  if (!word.ai) return null;
  return (
    <span className="inline-flex flex-wrap items-center gap-1">
      <StatusBadge tone={word.ai.confidence === "high" ? "ok" : "warning"}>
        {t(`lxxReview.badge.${word.ai.confidence}`)}
      </StatusBadge>
      {word.ai.prefilled ? (
        <span className="text-xs text-fg-muted">{t("lxxReview.badge.prefilled")}</span>
      ) : null}
    </span>
  );
}

function Source({ word }: { word: LxxReviewWord }) {
  const { t } = useTranslation();
  if (word.tag) {
    return (
      <StatusBadge tone="neutral">
        {t(`lxxReview.source.${word.tag.source}`)} · {t(`lxxReview.status.${word.tag.status}`)}
      </StatusBadge>
    );
  }
  if (word.ai) {
    return (
      <StatusBadge tone="neutral">
        {t("lxxReview.source.ai")} · {t("lxxReview.status.proposed")}
      </StatusBadge>
    );
  }
  return null;
}

interface RowProps {
  word: LxxReviewWord;
  draft: WordDraft | undefined;
  errors: WordDraftError[];
  hebrewById: ReadonlyMap<number, LxxReviewHebrewWord>;
  active: boolean;
  /** Editor open under this word (only ever true for the active word). */
  editing: boolean;
  onActivate: (lxxWordId: number) => void;
  onHoverWord?: (lxxWordId: number | undefined) => void;
  onChange: (lxxWordId: number, patch: Partial<WordDraft>) => void;
  onMorphologyValidity: (lxxWordId: number, code: string, valid: boolean | undefined) => void;
  onResetWord: (lxxWordId: number) => void;
  queryRef?: React.Ref<HTMLInputElement>;
  codeRef?: React.Ref<HTMLInputElement>;
}

function editorProps(props: RowProps) {
  const { word, draft, editing, onChange } = props;
  if (!(editing && draft)) return undefined;
  return {
    draft,
    errors: props.errors,
    onChange: (patch: Partial<WordDraft>) => onChange(word.id, patch),
    onMorphologyValidity: (code: string, valid: boolean | undefined) =>
      props.onMorphologyValidity(word.id, code, valid),
    onClearTag: () => onChange(word.id, { lemma: "", strongs: "", morphology: "" }),
    onReset: () => props.onResetWord(word.id),
    queryRef: props.queryRef,
    codeRef: props.codeRef,
  };
}

/** One word as a card (below md). Memoized: a click or hover elsewhere in the unit does not re-render it. */
const WordCard = memo(function WordCard(props: RowProps) {
  const { t } = useTranslation();
  const { word, active, onActivate } = props;
  const view = viewWord(word, props.draft, props.errors, props.hebrewById);
  const form = editorProps(props);
  return (
    <li
      aria-current={active ? "true" : undefined}
      className={`flex flex-col gap-2 rounded-md border border-l-4 p-2 ${active ? "border-accent bg-surface-muted" : "border-border"}`}
    >
      <p className="flex items-baseline gap-2">
        <span className="text-sm text-fg-muted">{word.position}</span>
        <Button
          id={`lxx-word-${word.id}`}
          variant="inline"
          className="original-text text-xl"
          onFocus={() => onActivate(word.id)}
          onClick={() => onActivate(word.id)}
        >
          {word.greek}
        </Button>
        {view.invalid ? (
          <StatusBadge tone="error">{t("lxxReview.badge.invalid")}</StatusBadge>
        ) : null}
      </p>
      <dl className="grid grid-cols-2 gap-x-3 gap-y-1 text-sm">
        <dt className="text-fg-muted">{t("lxxReview.col.lemma")}</dt>
        <dd>
          <FieldText field={view.lemma} original />
        </dd>
        <dt className="text-fg-muted">{t("lxxReview.col.strongs")}</dt>
        <dd>
          <FieldText field={view.strongs} />
        </dd>
        <dt className="text-fg-muted">{t("lxxReview.col.morphology")}</dt>
        <dd>
          <FieldText field={view.morphology} />
        </dd>
        <dt className="text-fg-muted">{t("lxxReview.col.hebrew")}</dt>
        <dd>
          <HebrewCell view={view} />
          <MaculaDifference word={word} hebrewById={props.hebrewById} />
        </dd>
        <dt className="text-fg-muted">{t("lxxReview.col.confidence")}</dt>
        <dd>
          <Confidence word={word} />
        </dd>
        <dt className="text-fg-muted">{t("lxxReview.col.source")}</dt>
        <dd>
          <Source word={word} />
        </dd>
      </dl>
      {form ? <WordEditor {...form} /> : null}
    </li>
  );
});

/** One word as a table row (md and up), with the editor row below it while editing. Memoized like `WordCard`. */
const WordRow = memo(function WordRow(props: RowProps) {
  const { t } = useTranslation();
  const { word, active, onActivate, onHoverWord } = props;
  const view = viewWord(word, props.draft, props.errors, props.hebrewById);
  const form = editorProps(props);
  return (
    <Fragment>
      <tr
        id={`lxx-word-${word.id}`}
        tabIndex={0}
        aria-current={active ? "true" : undefined}
        className={active ? "bg-surface-muted" : undefined}
        onFocus={() => onActivate(word.id)}
        onClick={() => onActivate(word.id)}
        onMouseEnter={() => onHoverWord?.(word.id)}
        onMouseLeave={() => onHoverWord?.(undefined)}
      >
        <td
          className={`border-l-2 px-2 py-1 text-fg-muted ${active ? "border-accent" : "border-transparent"}`}
        >
          {word.position}
          {view.invalid ? <span className="sr-only">{t("lxxReview.badge.invalid")}</span> : null}
        </td>
        <td className="original-text px-2 py-1">{word.greek}</td>
        <td className="px-2 py-1">
          <FieldText field={view.lemma} original />
        </td>
        <td className="px-2 py-1">
          <FieldText field={view.strongs} />
        </td>
        <td className="px-2 py-1">
          <FieldText field={view.morphology} />
        </td>
        <td className="px-2 py-1">
          <HebrewCell view={view} />
          <MaculaDifference word={word} hebrewById={props.hebrewById} />
        </td>
        <td className="px-2 py-1">
          <Confidence word={word} />
        </td>
        <td className="px-2 py-1">
          <Source word={word} />
        </td>
      </tr>
      {form ? <WordEditorRow colSpan={COLUMNS.length} {...form} /> : null}
    </Fragment>
  );
});

/**
 * Word table of one unit (06a): Position | Griechisch | Lemma | Strong's | Bestimmung | Hebräisch | Sicherheit | Quelle.
 * Below md every word is a card (`ul`) with all fields, the editor opens inside the card. A row takes focus (Tab) and click to
 * become the active word; changed cells are marked, a stored value the AI replaced is struck through. The rows are memoized
 * and get stable props, so a click or hover re-renders only the rows whose own state changed.
 */
export const WordTable = memo(function WordTable(props: WordTableProps) {
  const { t } = useTranslation();
  const desktop = useMediaQuery("(min-width: 48rem)");
  const { words, hebrew, activeWordId, editing } = props;
  const drafts = props.drafts ?? NO_DRAFTS;
  const hebrewById = useMemo(() => new Map(hebrew.map((h) => [h.id, h])), [hebrew]);
  const rowProps = (word: LxxReviewWord) => ({
    word,
    draft: drafts.get(word.id),
    errors: props.errors.get(word.id) ?? NO_ERRORS,
    hebrewById,
    active: word.id === activeWordId,
    editing: editing && word.id === activeWordId,
    onActivate: props.onActivate,
    onHoverWord: props.onHoverWord,
    onChange: props.onChange,
    onMorphologyValidity: props.onMorphologyValidity,
    onResetWord: props.onResetWord,
    queryRef: props.queryRef,
    codeRef: props.codeRef,
  });

  if (!desktop) {
    return (
      <ul className="flex flex-col gap-2">
        {words.map((word) => (
          <WordCard key={word.id} {...rowProps(word)} />
        ))}
      </ul>
    );
  }

  return (
    <table className="w-full text-sm">
      <thead>
        <tr className="text-left text-fg-muted">
          {COLUMNS.map((column) => (
            <th key={column} scope="col" className="px-2 py-1 font-medium">
              {t(`lxxReview.col.${column}`)}
            </th>
          ))}
        </tr>
      </thead>
      <tbody>
        {words.map((word) => (
          <WordRow key={word.id} {...rowProps(word)} />
        ))}
      </tbody>
    </table>
  );
});
