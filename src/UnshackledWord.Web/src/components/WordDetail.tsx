import { Fragment, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { formatMorphology, splitMorphology } from "@/lib/bible/morphology";
import { useGreekEditions } from "@/lib/bible/queries";
import type { WordSpeakerInfo } from "@/lib/bible/speakers";
import type {
  GetWordDetailResponse,
  MappingProvenance,
  MappingStatus,
  NamedEntity,
  OriginalLanguage,
  OriginalReading,
  ReadingEditions,
  WordToken,
} from "@/lib/bible/types";
import { mappingStatus, normalizeStrongs } from "@/lib/bible/wordDetail";
import { withoutPunctuation } from "@/lib/bible/words";
import { grammarPath } from "@/lib/grammar/path";
import { useGrammarLemmaKeys } from "@/lib/grammar/queries";
import { Button, buttonClasses } from "./Button";
import { EditionList } from "./EditionList";
import { Icon } from "./Icon";
import { LxxEquivalentLine } from "./LxxEquivalentLine";
import { PlaceLocation } from "./PlaceLocation";
import { ScriptureText } from "./ScriptureText";
import { SpeakerName } from "./SpeakerName";

export interface WordDetailProps {
  /** the open Elberfelder word (shown at once, while its detail loads) */
  word: WordToken;
  status: "pending" | "error" | "success";
  detail?: GetWordDetailResponse;
  /** who says the word (roadmap 0041.5f); absent = the narrator or open: no line */
  speaker?: WordSpeakerInfo;
  /** Lines of the word's colour tags (`ColorTagLines`), below the speaker. */
  colorTags?: ReactNode;
  onRetry: () => void;
  /** `summary`: only the word, its meaning and form (peek of the `StudySheet`). */
  view?: "full" | "summary";
  /** ‹ and ›: the word before or after this one */
  onStep?: (step: -1 | 1) => void;
  hasPrevious?: boolean;
  hasNext?: boolean;
  /** opens the mapping editor; only passed for logged-in users */
  onEditMapping?: () => void;
  /** show the "sample data" badge (mock source) */
  isSample?: boolean;
}

const LANG_TAG: Record<OriginalLanguage, string> = { greek: "grc", hebrew: "he", aramaic: "arc" };
const originalAttributes = (language: OriginalLanguage) => ({
  lang: LANG_TAG[language],
  dir: language === "greek" ? undefined : "rtl",
});

const readingKey = (reading: OriginalReading) => `${reading.stepWordId}-${reading.strongs}`;

const RENDERINGS_MAX = 4;

const STATUS_CLASSES: Record<MappingStatus, string> = {
  aiSuggested: "border-border text-fg-muted",
  confirmed: "border-accent text-accent",
  manual: "border-accent text-accent",
  carried: "border-border text-fg-muted",
};

/** A gloss that says something; the data has "–" for words without a meaning of their own. */
const glossOf = (gloss: string | undefined) =>
  gloss && /\p{L}/u.test(gloss) ? gloss.trim() : undefined;

function Note({ children }: { children: ReactNode }) {
  return (
    <p role="note" className="mt-2 text-sm text-fg-muted">
      {children}
    </p>
  );
}

function StepButtons({
  onStep,
  hasPrevious,
  hasNext,
}: Required<Pick<WordDetailProps, "onStep">> & { hasPrevious: boolean; hasNext: boolean }) {
  const { t } = useTranslation();
  const button = (step: -1 | 1, enabled: boolean) => {
    const label = t(step < 0 ? "bible.wordDetail.previousWord" : "bible.wordDetail.nextWord");
    return (
      <Button
        variant="ghost"
        size="sm"
        className="size-11 shrink-0 text-fg-muted"
        aria-label={label}
        title={label}
        disabled={!enabled}
        onClick={() => onStep(step)}
      >
        <Icon name={step < 0 ? "previous" : "next"} size="md" />
      </Button>
    );
  };
  return (
    <div className="flex shrink-0">
      {button(-1, hasPrevious)}
      {button(1, hasNext)}
    </div>
  );
}

/** Original word with transliteration; `german` is added to the line for the open word. */
function ReadingHead({
  reading,
  german,
  compact = false,
}: {
  reading: OriginalReading;
  german?: string;
  compact?: boolean;
}) {
  const { t } = useTranslation();
  return (
    <>
      <p
        {...originalAttributes(reading.language)}
        className={`w-fit max-w-full break-words font-original leading-tight ${compact ? "text-2xl" : "text-3xl"}`}
      >
        {reading.original}
      </p>
      <p className={compact ? "text-fg-muted" : "mt-1 text-fg-muted"}>
        {reading.transliteration && <i className="me-2">{reading.transliteration}</i>}
        {german && (
          <span lang="de" className="font-scripture">
            {t("bible.wordDetail.germanWord", { word: german })}
          </span>
        )}
      </p>
    </>
  );
}

/** Meaning in this place, then the general one if it differs; part of speech and form. */
function ReadingMeaning({ reading, compact }: { reading: OriginalReading; compact: boolean }) {
  const { t } = useTranslation();
  const here = glossOf(reading.contextGloss);
  const general = glossOf(reading.gloss);
  const differs = here && general && here.toLowerCase() !== general.toLowerCase();
  const lead = here ?? general;
  const morphology = reading.morphology && splitMorphology(reading.morphology, t);
  const label = (key: "gloss" | "contextGloss") => t(`bible.wordDetail.field.${key}`);
  return (
    <>
      {lead && (
        <p className={compact ? "mt-1" : "mt-4"}>
          <span className="text-sm text-fg-muted">
            {label(differs ? "contextGloss" : "gloss")}:
          </span>{" "}
          <span lang="en" className={`font-scripture ${compact ? "text-lg" : "text-xl"}`}>
            {lead}
          </span>
        </p>
      )}
      {differs && (
        <p className="text-sm text-fg-muted">
          {label("gloss")}: <span lang="en">{general}</span>
        </p>
      )}
      {morphology && (
        <p className="mt-1 text-fg-muted">
          {morphology.partOfSpeech && (
            <strong className="font-semibold text-fg">{morphology.partOfSpeech}</strong>
          )}{" "}
          <span>{morphology.form}</span>
        </p>
      )}
    </>
  );
}

function SpeakerLine({ speaker }: { speaker: WordSpeakerInfo }) {
  const { t } = useTranslation();
  return (
    <div className="word-speaker mt-1">
      <p className="flex flex-wrap items-center gap-2">
        <span className="text-sm text-fg-muted">{t("bible.speakers.word")}</span>
        <SpeakerName name={speaker.name} color={speaker.color} />
      </p>
      {speaker.alternatives.length > 0 && (
        <p className="text-sm text-fg-muted">
          {t("bible.speakers.uncertain", { names: speaker.alternatives.join(", ") })}
        </p>
      )}
    </div>
  );
}

/** Loads the edition catalog only when a reading has editions, so Hebrew words and Greek words in all editions fetch nothing. */
function ReadingEditionsSection({ editions }: { editions: ReadingEditions }) {
  const { data: catalog } = useGreekEditions();
  return <EditionList editions={editions} catalog={catalog} />;
}

function EntityLine({ entity }: { entity: NamedEntity }) {
  const { t } = useTranslation();
  return (
    <p className="mt-2 text-sm">
      <span className="text-fg-muted">{t(`bible.wordDetail.entity.${entity.kind}`)}: </span>
      <span lang="en">
        {entity.name}, {entity.brief}
      </span>
    </p>
  );
}

/** What only some readings have: word part, shared original, person or place, morphemes, editions. */
function ReadingExtras({
  reading,
  sharedWith,
}: {
  reading: OriginalReading;
  sharedWith?: string[];
}) {
  const { t } = useTranslation();
  const original = originalAttributes(reading.language);
  return (
    <>
      {reading.germanWordPart && (
        <p className="mt-2 text-sm text-fg-muted">
          {t("bible.wordDetail.germanPart", { part: reading.germanWordPart })}
        </p>
      )}
      {sharedWith && sharedWith.length > 0 && (
        <p className="mt-2 text-sm text-fg-muted">
          {t("bible.wordDetail.sharedWith", { words: sharedWith.join(", ") })}
        </p>
      )}
      {reading.entity && <EntityLine entity={reading.entity} />}
      {reading.entity?.location && (
        <PlaceLocation
          key={reading.entity.location.sourceUrl}
          location={reading.entity.location}
          name={reading.entity.name}
        />
      )}
      {reading.morphemes && reading.morphemes.length > 0 && (
        <div className="mt-3 text-sm">
          <h3 className="text-fg-muted">{t("bible.wordDetail.field.morphemes")}</h3>
          <ol className="mt-1 space-y-1">
            {reading.morphemes.map((m, i) => (
              // biome-ignore lint/suspicious/noArrayIndexKey: morphemes are static and ordered by word position
              <li key={`${m.role}-${i}`} className="flex flex-wrap items-baseline gap-x-2">
                <span className="text-fg-muted">{t(`bible.wordDetail.morpheme.${m.role}`)}</span>
                <span {...original} className="font-original text-lg">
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
      {reading.language === "greek" && reading.editions && (
        <ReadingEditionsSection editions={reading.editions} />
      )}
    </>
  );
}

/** How the Elberfelder translates the word, the ways to all its places and forms, and the lexicon. */
function ReadingUse({ reading }: { reading: OriginalReading }) {
  const { t } = useTranslation();
  const normalized = normalizeStrongs(reading.strongs);
  const lemmaKeys = useGrammarLemmaKeys(normalized).data ?? [];
  const original = originalAttributes(reading.language);
  const renderings = reading.renderings?.slice(0, RENDERINGS_MAX) ?? [];
  const most = Math.max(...renderings.map((r) => r.count), 1);
  const { lexicon } = reading;
  return (
    <>
      {renderings.length > 0 && (
        <>
          <h3 className="mt-5 mb-2 text-sm text-fg-muted">
            {t(`bible.wordDetail.renderingsTitle.${reading.language === "greek" ? "nt" : "ot"}`, {
              lemma: reading.lemma ?? reading.original,
            })}
          </h3>
          <ul className="space-y-1">
            {renderings.map((r) => (
              <li key={r.word} className="flex items-center gap-3">
                <span lang="de" className="w-32 shrink-0 break-words font-scripture">
                  {r.word}
                </span>
                <svg aria-hidden="true" className="h-1.5 w-0 min-w-0 flex-1 rounded-full">
                  <rect
                    width={`${(r.count / most) * 100}%`}
                    height="100%"
                    className="fill-accent"
                  />
                </svg>
                <span className="w-12 shrink-0 text-end text-sm tabular-nums text-fg-muted">
                  {r.count}×
                </span>
              </li>
            ))}
          </ul>
        </>
      )}
      {normalized && (
        <div className="mt-4 flex flex-wrap gap-2">
          <Link
            to={`/bible/strongs/${normalized}`}
            className={`min-h-10 ${buttonClasses({ variant: "primary", size: "sm" })}`}
          >
            {reading.occurrenceCount === undefined
              ? t("bible.wordDetail.allOccurrences")
              : t("bible.wordDetail.allOccurrencesCount", { count: reading.occurrenceCount })}
          </Link>
          {lemmaKeys.map((key) => (
            <Link
              key={key}
              to={grammarPath(key)}
              className={`min-h-10 ${buttonClasses({ variant: "secondary", size: "sm" })}`}
            >
              {t("bible.wordDetail.allForms")}
              {lemmaKeys.length > 1 && ` (${key})`}
            </Link>
          ))}
        </div>
      )}
      <details className="mt-4 border-t border-border text-sm">
        <summary className="cursor-pointer py-3">
          {t("bible.wordDetail.field.definition")} · <span>{reading.strongs}</span>
        </summary>
        <div className="pb-3 text-fg-muted">
          <p>
            {reading.lemma && (
              <>
                {t("bible.wordDetail.field.lemma")}:{" "}
                <bdi {...original} className="font-original text-lg text-fg">
                  {reading.lemma}
                </bdi>{" "}
              </>
            )}
            {reading.morphology && <code>{reading.morphology.code}</code>}
          </p>
          {lexicon?.definition && (
            <p lang="en" className="mt-2 break-words text-base">
              <ScriptureText text={lexicon.definition} segments={lexicon.definitionSegments} />
              {lexicon.definitionTruncated && <span> {t("bible.wordDetail.truncated")}</span>}
            </p>
          )}
        </div>
      </details>
    </>
  );
}

/** Words of the verse that stand for the same original word as the open one, in verse order. */
function Phrase({ detail }: { detail: GetWordDetailResponse }) {
  const { t } = useTranslation();
  const words = [
    ...(detail.coMappedWords ?? []),
    {
      wordId: detail.wordId,
      wordInContext: detail.wordInContext,
      positionInVerse: detail.positionInVerse,
    },
  ].sort((a, b) => a.positionInVerse - b.positionInVerse);
  return (
    <p className="mt-2 text-sm text-fg-muted">
      {t("bible.wordDetail.phrase")}{" "}
      <span lang="de" className="font-scripture text-base text-fg">
        {words.map((w, i) => (
          <Fragment key={w.wordId}>
            {i > 0 && " "}
            {w.wordId === detail.wordId ? <strong>{w.wordInContext}</strong> : w.wordInContext}
          </Fragment>
        ))}
      </span>
    </p>
  );
}

function MappingLine({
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
  const status = mapping && mappingStatus(mapping);
  if (!mapping && !onEditMapping) return null;
  return (
    <div className="mt-4 flex flex-wrap items-center gap-2 border-t border-border pt-3 text-sm text-fg-muted">
      {mapping && status && (
        <p className="me-auto">
          <span className={`me-1 rounded-sm border px-1 text-xs ${STATUS_CLASSES[status]}`}>
            {t(`bible.wordDetail.mapping.status.${status}`)}
          </span>{" "}
          {t(`bible.wordDetail.mapping.since.${mapping.source}`, { date: date(mapping.createdAt) })}
          {mapping.model && <> ({mapping.model})</>}
          {mapping.confirmedAt && (
            <> · {t("bible.wordDetail.mapping.confirmedAt", { date: date(mapping.confirmedAt) })}</>
          )}
        </p>
      )}
      {onEditMapping && (
        <Button variant="secondary" size="sm" onClick={onEditMapping}>
          {t("bible.wordDetail.mapping.edit")}
        </Button>
      )}
    </div>
  );
}

/**
 * Everything the reader shows about one Elberfelder word, in the order of roadmap 0039 (04-word-detail). It knows neither
 * its position nor its size: from a container width of 36rem it uses two columns.
 */
export function WordDetail({
  word,
  status,
  detail,
  speaker,
  colorTags,
  onRetry,
  view = "full",
  onStep,
  hasPrevious = false,
  hasNext = false,
  onEditMapping,
  isSample,
}: WordDetailProps) {
  const { t } = useTranslation();
  const german = withoutPunctuation(word.text);
  const loaded = status === "success" ? detail : undefined;
  const readings = loaded?.readings ?? [];
  const [first, ...others] = readings;
  const full = view === "full";

  const coMapped = loaded?.coMappedWords ?? [];
  const parent = coMapped.find((w) => w.relation === "parent");
  const sharedWith = (reading: OriginalReading) =>
    others.length > 0
      ? reading.sharedWithWordIds
          ?.map((id) => coMapped.find((w) => w.wordId === id)?.wordInContext)
          .filter((w) => w !== undefined)
      : undefined;

  const footer = loaded && (
    <>
      <MappingLine mapping={loaded.mapping} onEditMapping={onEditMapping} />
      {first && (
        <p className="mt-2 text-xs text-fg-muted">
          {t("bible.wordDetail.attribution")}
          {isSample && (
            <span className="ms-2 rounded-sm bg-surface-muted px-1">
              {t("bible.wordDetail.sample")}
            </span>
          )}
        </p>
      )}
    </>
  );

  return (
    <div className="@container min-w-0">
      <div className="grid gap-x-9 @xl:grid-cols-2">
        <div className="min-w-0">
          <div className="flex items-start gap-1">
            <div className="min-w-0 flex-1">
              {first ? (
                <ReadingHead reading={first} german={german} compact={!full} />
              ) : (
                <p lang="de" className="font-scripture text-2xl">
                  {t("bible.wordDetail.germanWord", { word: german })}
                </p>
              )}
            </div>
            {onStep && <StepButtons onStep={onStep} hasPrevious={hasPrevious} hasNext={hasNext} />}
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
          {loaded && !first && (
            <p className="mt-2 text-fg-muted">
              {loaded.isAddedWord && parent
                ? t("bible.wordDetail.addedWordFor", { parent: parent.wordInContext })
                : t(`bible.wordDetail.${loaded.isAddedWord ? "addedWord" : "noMapping"}`)}
            </p>
          )}
          {first && <ReadingMeaning reading={first} compact={!full} />}
          {!full && first?.entity && <EntityLine entity={first.entity} />}
          {full && first?.lxx && <LxxEquivalentLine {...first.lxx} />}
          {speaker && <SpeakerLine speaker={speaker} />}
          {colorTags}
          {others.length > 0 && (
            <p className="mt-2 text-sm text-fg-muted">
              {t("bible.wordDetail.readings", { count: readings.length })}
            </p>
          )}
          {full && loaded?.revision && (
            <Note>
              {t("bible.wordDetail.revision.note")}
              {loaded.revision.change === "changed" && loaded.revision.baseWord && (
                <>
                  {" "}
                  · {t("bible.wordDetail.revision.replaced", { word: loaded.revision.baseWord })}
                </>
              )}
            </Note>
          )}
          {full &&
            loaded?.hints?.map((hint) => (
              <Note key={hint}>{t(`bible.wordDetail.hint.${hint}`)}</Note>
            ))}
          {full && loaded && first && coMapped.length > 0 && <Phrase detail={loaded} />}
          {full && first && <ReadingExtras reading={first} sharedWith={sharedWith(first)} />}
          {full && !first && footer}
        </div>
        {full && first && (
          <div className="min-w-0">
            <ReadingUse key={readingKey(first)} reading={first} />
            {others.length === 0 && footer}
          </div>
        )}
      </div>
      {full &&
        others.map((reading) => (
          <section
            key={readingKey(reading)}
            aria-label={`${t(`bible.wordDetail.language.${reading.language}`)} ${reading.original}`}
            className="mt-5 grid gap-x-9 border-t border-border pt-5 @xl:grid-cols-2"
          >
            <div className="min-w-0">
              <ReadingHead reading={reading} />
              <ReadingMeaning reading={reading} compact={false} />
              {reading.lxx && <LxxEquivalentLine {...reading.lxx} />}
              <ReadingExtras reading={reading} sharedWith={sharedWith(reading)} />
            </div>
            <div className="min-w-0">
              <ReadingUse reading={reading} />
            </div>
          </section>
        ))}
      {full && others.length > 0 && footer}
    </div>
  );
}
