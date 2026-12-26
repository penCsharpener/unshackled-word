import { memo, useCallback, useId, useLayoutEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { lxxReference } from "@/lib/bible/lxx";
import { type OriginalSelectHandler, useOriginalWord } from "@/lib/bible/originalMark";
import { type SpeakerStore, useOriginalSpeaker } from "@/lib/bible/speakers";
import {
  type ArcEdge,
  type ArcPath,
  arcPaths,
  useSyntaxArcMode,
  visibleArcs,
} from "@/lib/bible/syntaxArcs";
import { type SyntaxHoverStore, type SyntaxRole, useSyntaxMarks } from "@/lib/bible/syntaxHover";
import type {
  BibleStructureBook,
  SyntaxTarget,
  SyntaxWord,
  VerseMappingOriginalWord,
} from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import { Button } from "./Button";
import { VARIANT_MARK } from "./OriginalVerse";
import {
  WordTipCard,
  type WordTipSyntax,
  type WordTipSyntaxLine,
  type WordTipSyntaxTarget,
} from "./WordTipCard";

export interface SyntaxVerseProps {
  verse: number;
  /** book and chapter of the verse, to tell a target in this verse from one elsewhere */
  bookId: number;
  chapter: number;
  language: "greek" | "hebrew";
  /** The STEP words of the verse (as in the Grundtext panel). */
  steps: readonly VerseMappingOriginalWord[];
  /** Syntax of the STEP words that have a MACULA counterpart; the others are shown muted. */
  words: readonly SyntaxWord[];
  store: SyntaxHoverStore;
  books?: BibleStructureBook[];
  /** A chip was clicked: scroll to the target verse, or open its chapter and flash the word. */
  onNavigate: (target: SyntaxTarget) => void;
  /** Open word of the reader, marked here too. */
  selection?: WordSelectionStore;
  /** A click on a word; stable. */
  onSelectWord?: OriginalSelectHandler;
  /** Speaker colours; each word and chip subscribes to its own. */
  speakers?: SpeakerStore;
}

/** Trailing punctuation of a form ("Χριστοῦ," → "Χριστοῦ"). */
export function bareForm(form: string): string {
  return form.replace(/[,.;:·׃·]+$/u, "");
}

/** Classes per hover role: colour plus an underline style, never colour alone (`bg-mark-*` like the reader's marks). */
const ROLE_CLASSES: Record<SyntaxRole, string> = {
  self: "bg-mark-linked outline-2 outline-offset-1 outline-accent",
  head: "bg-mark-same underline decoration-solid decoration-2 underline-offset-4",
  dep: "bg-mark-related underline decoration-dotted decoration-2 underline-offset-4",
  ref: "bg-mark-link underline decoration-dashed decoration-2 underline-offset-4",
  flash: "bg-accent text-accent-fg outline-2 outline-offset-1 outline-accent",
};

interface CellProps {
  id: number;
  text: string;
  lang: string;
  label: string;
  elided: boolean;
  muted: boolean;
  ariaLabel: string;
  noteId?: string;
  note?: string;
  role: SyntaxRole | undefined;
  onHover: (id: number | undefined, muted: boolean) => void;
  selection?: WordSelectionStore;
  onSelect?: OriginalSelectHandler;
  speakers?: SpeakerStore;
}

/** One word with its relation label. Memoised: only the cells whose role changes re-render on a hover. */
const SyntaxWordCell = memo(function SyntaxWordCell({
  id,
  text,
  lang,
  label,
  elided,
  muted,
  ariaLabel,
  noteId,
  note,
  role,
  onHover,
  selection,
  onSelect,
  speakers,
}: CellProps) {
  const open = useOriginalWord(selection, id).mark === "open";
  const speaker = useOriginalSpeaker(speakers, id);
  const enter = () => onHover(id, muted);
  const leave = () => onHover(undefined, muted);
  return (
    <span className="syntax-cell inline-flex flex-col items-center">
      <Button
        variant="inline"
        data-syntax-word-id={id}
        data-speaker={speaker}
        lang={lang}
        aria-label={ariaLabel}
        aria-describedby={noteId}
        title={note}
        onMouseEnter={enter}
        onMouseLeave={leave}
        onFocus={enter}
        onBlur={leave}
        onClick={onSelect && ((event) => onSelect(id, event))}
        className={`px-1 ${muted ? `${VARIANT_MARK} syntax-muted` : ""} ${role ? ROLE_CLASSES[role] : open ? "bg-mark-same" : ""}`}
      >
        {text}
      </Button>
      {noteId ? (
        <span id={noteId} className="sr-only">
          {note}
        </span>
      ) : null}
      <span
        dir="ltr"
        className={`whitespace-nowrap font-sans text-xs leading-tight text-fg-muted ${elided ? "italic" : ""}`}
      >
        {label || " "}
      </span>
    </span>
  );
});

/** Form of a word in another place of the panel; coloured where the word is one of a loaded chapter. */
const ChipForm = memo(function ChipForm({
  id,
  form,
  lang,
  speakers,
}: {
  id: number | undefined;
  form: string;
  lang: string;
  speakers?: SpeakerStore;
}) {
  const speaker = useOriginalSpeaker(speakers, id ?? NO_WORD);
  return (
    <bdi lang={lang} data-speaker={speaker} className="font-original text-sm">
      {form}
    </bdi>
  );
});

const NO_WORD: readonly number[] = [];

interface ArcsProps {
  /** The word line; `null` until it is mounted (a child's layout effect runs before the parent's ref is set). */
  line: HTMLElement | null;
  edges: readonly ArcEdge[];
  activeId: number | undefined;
  rtl: boolean;
}

/** SVG overlay of the arcs, measured from the rendered words (geometry in `lib/bible/syntaxArcs.ts`). */
function SyntaxArcs({ line, edges, activeId, rtl }: ArcsProps) {
  const arcMode = useSyntaxArcMode();
  const [paths, setPaths] = useState<ArcPath[]>([]);
  const markerId = useId().replace(/:/g, "");
  useLayoutEffect(() => {
    if (!line || edges.length === 0) {
      setPaths((before) => (before.length === 0 ? before : []));
      return;
    }
    const measure = () => {
      const box = line.getBoundingClientRect();
      const rects = [...line.querySelectorAll<HTMLElement>("[data-syntax-word-id]")].map((el) => {
        const r = el.getBoundingClientRect();
        return {
          id: Number(el.dataset.syntaxWordId),
          left: r.left - box.left,
          top: r.top - box.top,
          width: r.width,
        };
      });
      const cell = line.querySelector<HTMLElement>(".syntax-cell");
      const space = cell ? Number.parseFloat(getComputedStyle(cell).paddingTop) - 3 : 0;
      const next = arcPaths(rects, edges, rtl, { width: box.width, space });
      setPaths((before) =>
        before.length === next.length && before.every((p, i) => p.d === next[i]?.d) ? before : next,
      );
    };
    measure();
    if (typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(measure);
    observer.observe(line);
    void document.fonts?.ready.then(measure);
    return () => observer.disconnect();
  }, [line, edges, rtl]);

  return (
    <svg aria-hidden="true" className="syntax-arcs">
      <defs>
        {[false, true].map((active) => (
          <marker
            key={String(active)}
            id={`${markerId}-${active ? "a" : "n"}`}
            data-active={active ? "" : undefined}
            viewBox="0 0 6 6"
            refX="5"
            refY="3"
            markerWidth="5"
            markerHeight="5"
            orient="auto-start-reverse"
          >
            <path d="M0,0 L6,3 L0,6 z" />
          </marker>
        ))}
      </defs>
      {visibleArcs(paths, arcMode, activeId).map((path) => {
        const active = activeId !== undefined && (path.from === activeId || path.to === activeId);
        return (
          <path
            key={`${path.from}-${path.to}-${path.kind}`}
            d={path.d}
            data-kind={path.kind}
            data-active={active ? "" : undefined}
            markerEnd={path.kind === "out" ? undefined : `url(#${markerId}-${active ? "a" : "n"})`}
          />
        );
      })}
    </svg>
  );
}

/**
 * The syntax of one Elberfelder verse (roadmap 0033.5f): the STEP words in one line, the relation under each word, arcs
 * from dependent to head, chips for heads, referents and implied subjects in other verses, STEP words without a MACULA
 * counterpart muted. Holds no hover state: the marks come from the store and are the same map instance until they change,
 * so a hover elsewhere does not re-render the verse.
 */
export const SyntaxVerse = memo(function SyntaxVerse({
  verse,
  bookId,
  chapter,
  language,
  steps,
  words,
  store,
  books,
  onNavigate,
  selection,
  onSelectWord,
  speakers,
}: SyntaxVerseProps) {
  const { t, i18n } = useTranslation();
  const rtl = language === "hebrew";
  const lang = rtl ? "he" : "grc";
  const [lineEl, setLineEl] = useState<HTMLDivElement | null>(null);
  const tipId = useId();
  const marks = useSyntaxMarks(store, verse);
  // a word without syntax data is not part of the store; its tip is local
  const [mutedHover, setMutedHover] = useState<number>();
  const onHover = useCallback(
    (id: number | undefined, muted: boolean) => {
      if (muted) setMutedHover(id);
      else store.hover(id);
    },
    [store],
  );

  const sorted = useMemo(() => [...steps].sort((a, b) => a.position - b.position), [steps]);
  const byId = useMemo(() => new Map(words.map((w) => [w.stepWordId, w])), [words]);
  const stepIds = useMemo(() => new Set(steps.map((s) => s.id)), [steps]);
  const edges = useMemo<ArcEdge[]>(
    () =>
      words.flatMap((w) =>
        w.head?.stepWordId !== undefined && stepIds.has(w.head.stepWordId)
          ? [{ from: w.stepWordId, to: w.head.stepWordId }]
          : [],
      ),
    [words, stepIds],
  );

  const refLabel = (target: SyntaxTarget) =>
    lxxReference({ ...target, subverse: 0 }, books, i18n.language);
  /** A target in this verse is an arc or shown on hover; anything else gets a chip. */
  const outside = (target: SyntaxTarget) =>
    !(target.stepWordId !== undefined && stepIds.has(target.stepWordId)) &&
    !(
      target.stepWordId === undefined &&
      target.bibleBookId === bookId &&
      target.chapter === chapter &&
      target.verse === verse
    );
  const chip = (kind: "head" | "referent" | "subject", target: SyntaxTarget, key: string) => {
    const reference = refLabel(target);
    return (
      <Button
        key={key}
        variant="chip"
        data-kind={kind}
        dir="ltr"
        className="mb-4 self-end"
        title={reference}
        onClick={() => onNavigate(target)}
      >
        {kind === "head" ? (
          <span>{t("bible.sidePanel.syntax.chipHead", { reference })}</span>
        ) : (
          <>
            <span className="text-fg-muted">
              {t(
                kind === "referent"
                  ? "bible.sidePanel.syntax.chipReferent"
                  : "bible.sidePanel.syntax.chipSubject",
              )}
            </span>{" "}
            <span>{reference}</span>
          </>
        )}{" "}
        <ChipForm
          id={target.stepWordId}
          form={bareForm(target.form)}
          lang={lang}
          speakers={speakers}
        />
      </Button>
    );
  };

  const relationShort = (word: SyntaxWord) =>
    t(`bible.sidePanel.syntax.relation.${word.relation}.short`, { defaultValue: word.relation });
  const relationLong = (word: SyntaxWord) =>
    t(`bible.sidePanel.syntax.relation.${word.relation}.long`, { defaultValue: word.relation });
  const notInMacula = t("bible.sidePanel.syntax.notInMacula", {
    edition: rtl ? "WLC" : "Nestle 1904",
  });

  const target = (t0: SyntaxTarget): WordTipSyntaxTarget => ({
    form: bareForm(t0.form),
    lang,
    where:
      t0.bibleBookId === bookId && t0.chapter === chapter && t0.verse === verse
        ? undefined
        : refLabel(t0),
  });
  const line = (key: string, targets: SyntaxTarget[], empty?: string): WordTipSyntaxLine => ({
    label: t(`bible.sidePanel.syntax.${key}`),
    targets: targets.map(target),
    empty,
  });

  const selfId = [...marks].find(([, role]) => role === "self")?.[0];
  const tipWordId = mutedHover ?? selfId;
  const tipStep = tipWordId === undefined ? undefined : steps.find((s) => s.id === tipWordId);
  const tipWord = tipWordId === undefined ? undefined : byId.get(tipWordId);
  let tip: WordTipSyntax | undefined;
  if (tipStep && !tipWord) {
    tip = { note: notInMacula };
  } else if (tipStep && tipWord) {
    const referredBy = [...(store.index().referredByOf.get(tipStep.id) ?? [])].flatMap((id) => {
      const form = store.index().formOf.get(id);
      const sourceVerse = store.index().verseOf.get(id);
      return form === undefined || sourceVerse === undefined
        ? []
        : [{ stepWordId: id, bibleBookId: bookId, chapter, verse: sourceVerse, form }];
    });
    tip = {
      relation: relationLong(tipWord),
      elided: tipWord.headElided ? t("bible.sidePanel.syntax.elided") : undefined,
      head: line("head", tipWord.head ? [tipWord.head] : [], t("bible.sidePanel.syntax.noHead")),
      referents: tipWord.referents?.length ? line("refersTo", tipWord.referents) : undefined,
      subject: tipWord.subjectRefs?.length ? line("subject", tipWord.subjectRefs) : undefined,
      referredBy: referredBy.length ? line("referredBy", referredBy) : undefined,
    };
  }

  const aligned = words.length > 0;
  return (
    <div>
      {!aligned && <p className="mb-1 text-fg-muted">{t("bible.sidePanel.syntax.empty")}</p>}
      <div
        ref={setLineEl}
        dir={rtl ? "rtl" : "ltr"}
        className={`relative flex flex-wrap items-start gap-x-1.5 gap-y-1 font-original leading-tight ${rtl ? "text-3xl" : "text-2xl"}`}
      >
        <SyntaxArcs line={lineEl} edges={edges} activeId={selfId} rtl={rtl} />
        {sorted.map((step) => {
          const word = byId.get(step.id);
          const muted = word === undefined;
          const long = word ? relationLong(word) : undefined;
          const short = word ? relationShort(word) : "";
          const elided = word?.headElided === true;
          return (
            <span key={step.id} className="contents">
              <SyntaxWordCell
                id={step.id}
                text={step.original}
                lang={lang}
                label={elided ? `${short} (${t("bible.sidePanel.syntax.elided")})` : short}
                elided={elided}
                muted={muted}
                ariaLabel={long ? `${step.original}, ${long}` : `${step.original}, ${notInMacula}`}
                noteId={muted ? `${tipId}-note-${step.id}` : undefined}
                note={muted ? notInMacula : undefined}
                role={marks.get(step.id)}
                onHover={onHover}
                selection={selection}
                onSelect={onSelectWord}
                speakers={speakers}
              />
              {word?.head && outside(word.head) ? chip("head", word.head, "head") : null}
              {word?.referents
                ?.filter(outside)
                .map((r, i) => chip("referent", r, `ref-${r.stepWordId ?? i}`))}
              {word?.subjectRefs
                ?.filter(outside)
                .map((r, i) => chip("subject", r, `subj-${r.stepWordId ?? i}`))}
            </span>
          );
        })}
      </div>
      {tip && tipStep ? (
        <WordTipCard id={tipId} original={bareForm(tipStep.original)} lang={lang} syntax={tip} />
      ) : null}
    </div>
  );
});
