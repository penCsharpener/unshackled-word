import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { bookName, chapterPath } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import type { ColorHit, ColorMarks } from "@/lib/colorLayers/types";
import { ColorStyleSample } from "./ColorStyleSample";
import { Switch } from "./Switch";

export const hitKey = (hit: ColorHit) => `${hit.lxxRefId}:${hit.position}:${hit.occurrence}`;

export interface ColorRuleHitListProps {
  hits: readonly ColorHit[];
  /** The style of the rule; keep the object stable. */
  marks: ColorMarks;
  /** Switched in the form and possibly not yet in `hits`: key of `hitKey` → left out. */
  choices: ReadonlyMap<string, boolean>;
  /** Keep stable. */
  onToggle: (hit: ColorHit, excluded: boolean) => void;
}

/**
 * The occurrences a colour rule hits, each with its verse, the hit words in the style of the rule and a switch that
 * leaves it out (roadmap 0044.8f).
 */
export function ColorRuleHitList({ hits, marks, choices, onToggle }: ColorRuleHitListProps) {
  const { i18n } = useTranslation();
  const books = useBibleStructure().data;
  return (
    <ul className="flex flex-col gap-2">
      {hits.map((hit) => {
        const book = books?.find((other) => other.id === hit.bibleBookId);
        return (
          <HitRow
            key={hitKey(hit)}
            hit={hit}
            book={book ? bookName(book, i18n.language) : String(hit.bibleBookId)}
            excluded={choices.get(hitKey(hit)) ?? hit.excluded}
            marks={marks}
            onToggle={onToggle}
          />
        );
      })}
    </ul>
  );
}

interface HitRowProps {
  hit: ColorHit;
  book: string;
  excluded: boolean;
  marks: ColorMarks;
  onToggle: (hit: ColorHit, excluded: boolean) => void;
}

/**
 * The preview is asked again after a switch and brings new objects for the same occurrences, so the row compares what it
 * shows: the words of a verse do not change, the hit ones may.
 */
const sameRow = (a: HitRowProps, b: HitRowProps) =>
  hitKey(a.hit) === hitKey(b.hit) &&
  a.hit.hits.join() === b.hit.hits.join() &&
  a.book === b.book &&
  a.excluded === b.excluded &&
  a.marks === b.marks &&
  a.onToggle === b.onToggle;

const HitRow = memo(function HitRow({ hit, book, excluded, marks, onToggle }: HitRowProps) {
  const { t } = useTranslation();
  const reference = t("colorLayers.tags.reference", {
    book,
    chapter: hit.chapter,
    verses: hit.verse,
  });
  const marked = excluded
    ? []
    : hit.words.flatMap((word, index) => (hit.hits.includes(word.position) ? [index] : []));
  return (
    <li className="flex flex-col gap-2 rounded-lg border border-border bg-surface p-3">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-sm">
        <Link
          to={`${chapterPath({ bookId: hit.bibleBookId, chapter: hit.chapter })}#v${hit.verse}`}
          className="text-accent hover:underline"
        >
          {reference}
        </Link>
        <span className="font-original">{hit.original}</span>
        <span className="flex-1 text-fg-muted">{hit.strongs}</span>
        <Switch
          checked={!excluded}
          onCheckedChange={(on) => onToggle(hit, !on)}
          aria-label={t("colorLayers.rule.colorHit", { reference, word: hit.original })}
        >
          {t("colorLayers.rule.color")}
        </Switch>
      </div>
      <ColorStyleSample
        variant="verse"
        marks={marks}
        words={hit.words.map((word) => word.text)}
        marked={marked}
      />
    </li>
  );
}, sameRow);
