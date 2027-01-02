import { useQuery } from "@tanstack/react-query";
import { memo, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { PlaceLocation } from "@/components/PlaceLocation";
import { PlaceMap } from "@/components/PlaceMap";
import {
  isInSection,
  type MapPlace,
  type MapSection,
  mapSectionOf,
  toMapPlace,
} from "@/lib/bible/places";
import { chapterPlacesQuery } from "@/lib/bible/sidePanel";
import type { ChapterPlace } from "@/lib/bible/types";

export interface ChapterPlacesProps {
  bookId: number;
  chapter: number;
  /** e.g. "Apostelgeschichte 13" */
  chapterLabel: string;
  /** Brings a verse of the chapter into view; `inSheet` as below. Stable. */
  onVerse: (verse: number, inSheet: boolean) => void;
  /** In the study sheet, which scrolls as a whole; otherwise the map stays and the list scrolls by itself. */
  inSheet?: boolean;
}

const SECTIONS: readonly MapSection[] = ["israel", "orient"];
const SOURCE_URL = "https://www.openbible.info/geo/";

/** The study tool "Orte" (roadmap 0048.5f): the places of the open chapter on a map and as a list. */
export const ChapterPlaces = memo(function ChapterPlaces(props: ChapterPlacesProps) {
  const { t } = useTranslation();
  const { bookId, chapter } = props;
  const { data, isError, refetch } = useQuery(chapterPlacesQuery(bookId, chapter));
  if (data?.places.length) {
    // the key: another chapter starts with its own section and nothing marked
    return <Places key={`${bookId}-${chapter}`} {...props} places={data.places} />;
  }
  if (!data && isError) {
    return (
      <div role="alert" className="flex items-center gap-2 text-xs">
        <span>{t("bible.place.chapter.error")}</span>
        <Button variant="ghost" size="sm" onClick={() => void refetch()}>
          {t("bible.retry")}
        </Button>
      </div>
    );
  }
  return (
    <p role="status" className="text-sm text-fg-muted">
      {t(data ? "bible.place.chapter.empty" : "bible.place.chapter.loading")}
    </p>
  );
});

/** Israel when at least half of the places on the map lie there, otherwise the whole map. */
function firstSection(places: readonly MapPlace[]): MapSection {
  const inIsrael = places.filter((place) => isInSection("israel", place)).length;
  return inIsrael * 2 >= places.length ? "israel" : "orient";
}

/** Owns the marked place and the section: marking one renders the map and the two entries that change. */
function Places({
  places,
  chapterLabel,
  onVerse,
  inSheet = false,
}: ChapterPlacesProps & { places: readonly ChapterPlace[] }) {
  const { t } = useTranslation();
  const mapPlaces = useMemo(
    () =>
      places
        .map((place) => toMapPlace(place.id, place.name, place.location))
        .filter((place) => place !== undefined && mapSectionOf(place) !== undefined) as MapPlace[],
    [places],
  );
  const onMap = useMemo(() => new Map(mapPlaces.map((place) => [place.key, place])), [mapPlaces]);
  const [active, setActive] = useState<string>();
  const [section, setSection] = useState(() => firstSection(mapPlaces));
  const map = useRef<HTMLDivElement>(null);
  const choose = useCallback(
    (id: string) => {
      const place = onMap.get(id);
      if (!place) return;
      setActive(id);
      // a place outside the shown section brings its own
      setSection((shown) => (isInSection(shown, place) ? shown : (mapSectionOf(place) ?? shown)));
      map.current?.scrollIntoView?.({ block: "nearest" });
    },
    [onMap],
  );
  return (
    <section
      aria-label={t("bible.place.chapter.label", { chapter: chapterLabel })}
      className={`flex flex-col gap-2 font-sans text-sm ${inSheet ? "" : "reader-pane-scroll"}`}
    >
      {mapPlaces.length > 0 && (
        <div ref={map} className="flex shrink-0 flex-col gap-2">
          <fieldset className="flex flex-wrap gap-1">
            <legend className="sr-only">{t("bible.place.chapter.section")}</legend>
            {SECTIONS.map((value) => (
              <Button
                key={value}
                variant="secondary"
                size="sm"
                aria-pressed={section === value}
                onClick={() => setSection(value)}
              >
                {t(`bible.place.chapter.${value}`)}
              </Button>
            ))}
          </fieldset>
          <PlaceMap
            places={mapPlaces}
            section={section}
            label={t("bible.place.chapter.map", { chapter: chapterLabel })}
            activeKey={active}
            onSelect={setActive}
          />
        </div>
      )}
      <ul className={inSheet ? undefined : "min-h-40 flex-1 overflow-y-auto"}>
        {places.map((place) => (
          <PlaceItem
            key={place.id}
            place={place}
            active={place.id === active}
            inSheet={inSheet}
            onChoose={onMap.has(place.id) ? choose : undefined}
            onVerse={onVerse}
          />
        ))}
      </ul>
      <p className="shrink-0 text-xs text-fg-muted">
        {t("bible.place.chapter.note")}{" "}
        <a
          href={SOURCE_URL}
          target="_blank"
          rel="noopener noreferrer"
          className="text-accent underline"
        >
          {t("bible.place.source")}
        </a>
      </p>
    </section>
  );
}

interface PlaceItemProps {
  place: ChapterPlace;
  active: boolean;
  /** Otherwise the entry scrolls into view when it becomes the marked one; in the sheet that would push the map away. */
  inSheet: boolean;
  /** Marks the place on the map; absent when it is not on the map. Stable. */
  onChoose?: (id: string) => void;
  onVerse: ChapterPlacesProps["onVerse"];
}

const PlaceItem = memo(function PlaceItem({
  place,
  active,
  inSheet,
  onChoose,
  onVerse,
}: PlaceItemProps) {
  const { t } = useTranslation();
  const item = useRef<HTMLLIElement>(null);
  useEffect(() => {
    if (active && !inSheet) item.current?.scrollIntoView?.({ block: "nearest" });
  }, [active, inSheet]);
  return (
    <li
      ref={item}
      className={`border-b border-border px-2 py-1 last:border-b-0 ${active ? "rounded-md bg-mark-same" : ""}`}
    >
      {onChoose ? (
        <Button
          variant="ghost"
          size="sm"
          lang="en"
          className="-mx-2 font-semibold"
          aria-pressed={active}
          onClick={() => onChoose(place.id)}
        >
          {place.name}
        </Button>
      ) : (
        <p lang="en" className="py-1 font-semibold">
          {place.name}
        </p>
      )}
      <PlaceLocation location={place.location} compact />
      <p className="flex flex-wrap items-center gap-x-1">
        <span className="text-fg-muted">{t("bible.place.chapter.verses")}</span>
        {place.verses.map((verse) => (
          <Button
            key={verse}
            variant="ghost"
            size="sm"
            className="min-w-8 underline"
            aria-label={t("bible.place.chapter.goToVerse", { verse })}
            onClick={() => onVerse(verse, inSheet)}
          >
            {verse}
          </Button>
        ))}
      </p>
    </li>
  );
});
