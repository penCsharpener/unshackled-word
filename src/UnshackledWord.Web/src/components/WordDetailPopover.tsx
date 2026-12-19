import { Fragment, useEffect, useId, useLayoutEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { track } from "@/lib/analytics";
import { formatMorphology } from "@/lib/bible/morphology";
import { useGreekEditions } from "@/lib/bible/queries";
import type {
  BibleStructureBook,
  CoMappedWord,
  GetWordDetailResponse,
  MappingProvenance,
  MappingStatus,
  Morpheme,
  OriginalLanguage,
  OriginalReading,
  ReadingEditions,
  WordToken,
} from "@/lib/bible/types";
import { mappingStatus, normalizeStrongs } from "@/lib/bible/wordDetail";
import { grammarPath } from "@/lib/grammar/path";
import { useGrammarLemmaKeys } from "@/lib/grammar/queries";
import { Button } from "./Button";
import { CrossReferenceList } from "./CrossReferenceList";
import { EditionList } from "./EditionList";
import { ScriptureText } from "./ScriptureText";

export type WordDetailCloseReason = "escape" | "button" | "outside";

export interface WordDetailPopoverProps {
  /** id for aria-controls on the trigger */
  id: string;
  /** the clicked Elberfelder word (header text while loading) */
  word: WordToken;
  status: "pending" | "error" | "success";
  detail?: GetWordDetailResponse;
  /** book names for the cross reference labels; the numeric book id is shown until they are loaded */
  books?: BibleStructureBook[];
  /** show the "sample data" badge (mock source) */
  isSample?: boolean;
  onRetry: () => void;
  onClose: (reason: WordDetailCloseReason) => void;
  /** opens the mapping editor; until the tagging UI exists the action is shown disabled */
  onEditMapping?: () => void;
  /**
   * `popover` (default): native popover next to the word, bottom sheet on small screens.
   * `margin`: a card in the page margin (from 1024px). Pinned: interactive with a close button;
   * not pinned: a display-only preview while hovering.
   */
  variant?: "popover" | "margin";
  pinned?: boolean;
  /** the verse of the word: with it the cross references show the target text on hover */
  verse?: { bookId: number; chapter: number; verse: number; level: number };
}

const LANG_TAG: Record<OriginalLanguage, string> = { greek: "grc", hebrew: "he", aramaic: "arc" };
const dirOf = (language: OriginalLanguage) => (language === "greek" ? undefined : "rtl");

const STATUS_CLASSES: Record<MappingStatus, string> = {
  aiSuggested: "border-border text-fg-muted",
  confirmed: "border-accent text-accent",
  manual: "border-accent text-accent",
  carried: "border-border text-fg-muted",
};

/** The German words that are translated together, in verse order; the open word is emphasised. */
function Phrase({ detail, coMapped }: { detail: GetWordDetailResponse; coMapped: CoMappedWord[] }) {
  const { t } = useTranslation();
  const words = [
    ...coMapped.map((w) => ({ id: w.wordId, text: w.wordInContext, position: w.positionInVerse })),
    { id: detail.wordId, text: detail.wordInContext, position: detail.positionInVerse },
  ].sort((a, b) => a.position - b.position);
  return (
    <p className="mt-2 text-sm text-fg-muted">
      {t("bible.wordDetail.phrase")}{" "}
      <span lang="de" className="font-scripture text-base text-fg">
        {words.map((w, i) => (
          <span key={w.id}>
            {i > 0 && " "}
            {w.id === detail.wordId ? <strong>{w.text}</strong> : w.text}
          </span>
        ))}
      </span>
    </p>
  );
}

function MappingFooter({
  mapping,
  onEditMapping,
}: {
  mapping?: MappingProvenance;
  onEditMapping?: () => void;
}) {
  const { t, i18n } = useTranslation();
  const date = (iso: string) =>
    new Intl.DateTimeFormat(i18n.language, { dateStyle: "medium", timeZone: "UTC" }).format(
      new Date(iso),
    );
  return (
    <div className="mt-4 border-t border-border pt-3 text-xs text-fg-muted">
      {mapping && (
        <p>
          {t(`bible.wordDetail.mapping.since.${mapping.source}`, { date: date(mapping.createdAt) })}
          {mapping.model && <> ({mapping.model})</>}
          {mapping.confirmedAt && (
            <> · {t("bible.wordDetail.mapping.confirmedAt", { date: date(mapping.confirmedAt) })}</>
          )}
        </p>
      )}
      <div className="mt-2 flex flex-wrap items-center gap-2">
        <Button variant="secondary" size="sm" disabled={!onEditMapping} onClick={onEditMapping}>
          {t("bible.wordDetail.mapping.edit")}
        </Button>
        {!onEditMapping && <span>{t("bible.wordDetail.mapping.editSoon")}</span>}
      </div>
    </div>
  );
}

/** Loads the edition catalog only when a reading has editions, so Hebrew words and Greek words in all editions fetch nothing. */
function ReadingEditionsSection({ editions }: { editions: ReadingEditions }) {
  const { data: catalog } = useGreekEditions();
  return <EditionList editions={editions} catalog={catalog} />;
}

function ReadingSection({
  reading,
  isFirst,
  sharedWith,
}: {
  reading: OriginalReading;
  isFirst: boolean;
  /** German words that share this original word, shown when there are several readings */
  sharedWith?: string[];
}) {
  const { t } = useTranslation();
  const headingId = useId();
  const lang = LANG_TAG[reading.language];
  const dir = dirOf(reading.language);
  const label = (key: string) => t(`bible.wordDetail.field.${key}`);
  const normalized = normalizeStrongs(reading.strongs);
  const strongsPath = normalized ? `/bible/strongs/${normalized}` : undefined;
  const lemmaKeys = useGrammarLemmaKeys(normalized).data ?? [];

  return (
    <section
      aria-labelledby={headingId}
      className={isFirst ? "" : "mt-4 border-t border-border pt-4"}
    >
      <h3 id={headingId} className="sr-only">
        {t(`bible.wordDetail.language.${reading.language}`)} {reading.original}
      </h3>
      {reading.germanWordPart && (
        <p className="text-sm text-fg-muted">
          {t("bible.wordDetail.germanPart", { part: reading.germanWordPart })}
        </p>
      )}
      {sharedWith && sharedWith.length > 0 && (
        <p className="text-sm text-fg-muted">
          {t("bible.wordDetail.sharedWith", { words: sharedWith.join(", ") })}
        </p>
      )}
      <p lang={lang} dir={dir} className="font-original text-2xl">
        {reading.original}
      </p>
      {reading.transliteration && <p className="italic text-fg-muted">{reading.transliteration}</p>}
      {reading.entity && (
        <p className="mt-1 text-sm">
          <span className="text-fg-muted">
            {t(`bible.wordDetail.entity.${reading.entity.kind}`)}:{" "}
          </span>
          <span lang="en">
            {reading.entity.name}, {reading.entity.brief}
          </span>
        </p>
      )}
      <dl className="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-sm">
        <dt className="text-fg-muted">{label("strongs")}</dt>
        <dd>
          <span>{reading.strongs}</span>
          {strongsPath && (
            <>
              {" · "}
              <Link to={strongsPath} className="text-accent underline">
                {t("bible.wordDetail.allOccurrences")}
              </Link>
              {lemmaKeys.map((key) => (
                <Fragment key={key}>
                  {" · "}
                  <Link to={grammarPath(key)} className="text-accent underline">
                    {lemmaKeys.length > 1
                      ? `${t("bible.wordDetail.allForms")} (${key})`
                      : t("bible.wordDetail.allForms")}
                  </Link>
                </Fragment>
              ))}
            </>
          )}
        </dd>
        {reading.lemma && (
          <>
            <dt className="text-fg-muted">{label("lemma")}</dt>
            <dd lang={lang} dir={dir}>
              {reading.lemma}
            </dd>
          </>
        )}
        {reading.occurrenceCount !== undefined && (
          <>
            <dt className="text-fg-muted">{label("occurrences")}</dt>
            <dd>
              {t(`bible.wordDetail.occurrences.${reading.language === "greek" ? "nt" : "ot"}`, {
                n: reading.occurrenceCount,
              })}
            </dd>
          </>
        )}
        {reading.morphology && (
          <>
            <dt className="text-fg-muted">{label("morphology")}</dt>
            <dd>
              {formatMorphology(reading.morphology, t)}{" "}
              <code className="text-xs text-fg-muted">{reading.morphology.code}</code>
            </dd>
          </>
        )}
        {reading.gloss && (
          <>
            <dt className="text-fg-muted">{label("gloss")}</dt>
            <dd lang="en">{reading.gloss}</dd>
          </>
        )}
        {reading.contextGloss && (
          <>
            <dt className="text-fg-muted">{label("contextGloss")}</dt>
            <dd lang="en">{reading.contextGloss}</dd>
          </>
        )}
      </dl>
      {reading.language === "greek" && reading.editions && (
        <ReadingEditionsSection editions={reading.editions} />
      )}
      {reading.renderings && reading.renderings.length > 0 && (
        <p className="mt-2 text-sm">
          {t("bible.wordDetail.renderings", {
            list: reading.renderings
              .map((r) => t("bible.wordDetail.rendering", { word: r.word, n: r.count }))
              .join(", "),
          })}
        </p>
      )}
      {reading.morphemes && reading.morphemes.length > 0 && (
        <div className="mt-2 text-sm">
          <p className="text-fg-muted">{label("morphemes")}</p>
          <ol className="mt-1 space-y-1">
            {reading.morphemes.map((m: Morpheme, i) => (
              // biome-ignore lint/suspicious/noArrayIndexKey: morphemes are static and ordered by word position
              <li key={`${m.role}-${i}`} className="flex flex-wrap items-baseline gap-x-2">
                <span className="text-fg-muted">{t(`bible.wordDetail.morpheme.${m.role}`)}</span>
                <span lang={lang} dir={dir} className="font-original text-lg">
                  {m.original}
                </span>
                {m.strongs && <span>{m.strongs}</span>}
                {m.gloss && <span lang="en">{m.gloss}</span>}
                {m.morphology && (
                  <span className="text-fg-muted">{formatMorphology(m.morphology, t)}</span>
                )}
              </li>
            ))}
          </ol>
        </div>
      )}
      {reading.lexicon?.definition && (
        <details className="mt-2 text-lg">
          <summary className="cursor-pointer text-fg-muted">{label("definition")}</summary>
          <p lang="en" className="mt-1">
            <ScriptureText
              text={reading.lexicon.definition}
              segments={reading.lexicon.definitionSegments}
            />
            {reading.lexicon.definitionTruncated && (
              <span className="text-fg-muted"> {t("bible.wordDetail.truncated")}</span>
            )}
          </p>
        </details>
      )}
    </section>
  );
}

export function WordDetailPopover({
  id,
  word,
  status,
  detail,
  books,
  isSample,
  onRetry,
  onClose,
  onEditMapping,
  variant = "popover",
  pinned = true,
  verse,
}: WordDetailPopoverProps) {
  const { t } = useTranslation();
  const headingId = useId();
  const rootRef = useRef<HTMLDivElement>(null);
  const onCloseRef = useRef(onClose);
  onCloseRef.current = onClose;

  const isPopover = variant === "popover";
  useLayoutEffect(() => {
    const el = rootRef.current;
    if (!el || !isPopover) return;
    if (typeof el.showPopover === "function") el.showPopover();
    el.focus();
  }, [isPopover]);

  useEffect(() => {
    if (!pinned) return;
    function onKeyDown(event: KeyboardEvent) {
      if (event.key !== "Escape") return;
      event.preventDefault();
      event.stopPropagation();
      onCloseRef.current("escape");
    }
    function onPointerDown(event: PointerEvent) {
      const target = event.target;
      if (!(target instanceof Node)) return;
      if (rootRef.current?.contains(target)) return;
      if (target instanceof Element && target.closest("[data-word-trigger]")) return;
      onCloseRef.current("outside");
    }
    document.addEventListener("keydown", onKeyDown, true);
    document.addEventListener("pointerdown", onPointerDown);
    return () => {
      document.removeEventListener("keydown", onKeyDown, true);
      document.removeEventListener("pointerdown", onPointerDown);
    };
  }, [pinned]);

  const readings = status === "success" ? (detail?.readings ?? []) : [];
  const success = status === "success" && detail !== undefined;
  // Counted once per opened detail, only when the reader pinned it (not for hover previews).
  const trackedLanguage = pinned && success ? readings[0]?.language : undefined;
  useEffect(() => {
    if (trackedLanguage)
      track("word-detail", { language: trackedLanguage === "greek" ? "grc" : "hbo" });
  }, [trackedLanguage]);
  const coMapped = success ? (detail.coMappedWords ?? []) : [];
  const parent = coMapped.find((w) => w.relation === "parent");
  const mapStatus = success && detail.mapping ? mappingStatus(detail.mapping) : undefined;
  const wordText = (id: number) => coMapped.find((w) => w.wordId === id)?.wordInContext;

  return (
    <div
      id={pinned ? id : undefined}
      ref={rootRef}
      {...(isPopover && { popover: "manual" })}
      {...(pinned && { role: "dialog", "aria-labelledby": headingId })}
      tabIndex={-1}
      className={
        isPopover
          ? "word-popover border border-border bg-surface p-4 text-fg shadow-lg"
          : `margin-card rounded-lg border border-border bg-surface p-4 text-fg shadow-lg ${pinned ? "" : "pointer-events-none"}`
      }
    >
      <div className="flex items-start justify-between gap-2">
        <h2 id={headingId} lang="de" className="font-scripture text-xl">
          <span className="sr-only">{t("bible.wordDetail.dialogLabel", { word: word.text })}</span>
          <span aria-hidden="true">{word.text}</span>
        </h2>
        <div className="flex items-center gap-2">
          {mapStatus && (
            <span className={`rounded-sm border px-1 text-xs ${STATUS_CLASSES[mapStatus]}`}>
              {t(`bible.wordDetail.mapping.status.${mapStatus}`)}
            </span>
          )}
          {isSample && (
            <span className="rounded-sm bg-surface-muted px-1 text-xs text-fg-muted">
              {t("bible.wordDetail.sample")}
            </span>
          )}
          {pinned && (
            <Button
              variant="ghost"
              size="sm"
              aria-label={t("bible.wordDetail.close")}
              onClick={() => onClose("button")}
            >
              ×
            </Button>
          )}
        </div>
      </div>

      {status === "pending" && (
        <p aria-busy="true" className="mt-2 text-fg-muted">
          {t("bible.wordDetail.loading")}
        </p>
      )}
      {status === "error" && (
        <div role="alert" className="mt-2 flex flex-wrap items-center gap-3">
          <p>{t("bible.wordDetail.error")}</p>
          <Button variant="secondary" size="sm" onClick={onRetry}>
            {t("bible.retry")}
          </Button>
        </div>
      )}
      {success && detail.revision && (
        <p role="note" className="mt-2 text-sm text-fg-muted">
          {t("bible.wordDetail.revision.note")}
          {detail.revision.change === "changed" && detail.revision.baseWord && (
            <> · {t("bible.wordDetail.revision.replaced", { word: detail.revision.baseWord })}</>
          )}
        </p>
      )}
      {success && coMapped.length > 0 && <Phrase detail={detail} coMapped={coMapped} />}
      {status === "success" && readings.length === 0 && (
        <p className="mt-2 text-fg-muted">
          {detail?.isAddedWord && parent
            ? t("bible.wordDetail.addedWordFor", { parent: parent.wordInContext })
            : t(detail?.isAddedWord ? "bible.wordDetail.addedWord" : "bible.wordDetail.noMapping")}
        </p>
      )}
      {success &&
        detail.hints?.map((hint) => (
          <p key={hint} role="note" className="mt-2 text-sm text-fg-muted">
            {t(`bible.wordDetail.hint.${hint}`)}
          </p>
        ))}
      {readings.length > 0 && (
        <div className="mt-2">
          {readings.length > 1 && (
            <p className="mb-2 text-sm text-fg-muted">
              {t("bible.wordDetail.readings", { count: readings.length })}
            </p>
          )}
          {readings.map((reading, index) => (
            <ReadingSection
              key={`${reading.stepWordId}-${reading.strongs}`}
              reading={reading}
              isFirst={index === 0}
              sharedWith={
                readings.length > 1
                  ? reading.sharedWithWordIds?.map(wordText).filter((w) => w !== undefined)
                  : undefined
              }
            />
          ))}
          <p className="mt-4 text-xs text-fg-muted">{t("bible.wordDetail.attribution")}</p>
        </div>
      )}
      {success && detail.crossReferences && detail.crossReferences.length > 0 && (
        <CrossReferenceList
          variant="details"
          references={detail.crossReferences}
          truncated={detail.crossReferencesTruncated}
          books={books}
          preview={verse}
        />
      )}
      {success && pinned && (
        <MappingFooter mapping={detail.mapping} onEditMapping={onEditMapping} />
      )}
    </div>
  );
}
