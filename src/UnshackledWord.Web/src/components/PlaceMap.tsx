import { useQuery } from "@tanstack/react-query";
import { type KeyboardEvent, memo, useLayoutEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  hasPin,
  isInSection,
  labelOf,
  type MapPlace,
  type MapSection,
  namedPlaces,
  projectionOf,
} from "@/lib/bible/places";

export interface PlaceMapProps {
  /** Places outside the section are left out. Keep the objects stable: each marker is memoized on its own. */
  places: MapPlace[];
  section: MapSection;
  /** Accessible name of the map. */
  label: string;
  /** Key of the marked place. */
  activeKey?: string;
  /** Makes the markers clickable; keep it stable. The same choice must exist as text, markers are no tab stops. */
  onSelect?: (key: string) => void;
}

/** Width in px until the map is measured: that of the section "israel". */
const FIRST_WIDTH = 320;

const percent = (share: number) => `${share * 100}%`;

type Outlines = Record<"land" | "lakes" | "rivers", string>;

/** Loaded with the first map, from our own host. */
const outlinesQuery = {
  queryKey: ["place-map", "outlines"],
  queryFn: async (): Promise<Outlines> => (await import("@/assets/maps/basemap.json")).default,
  staleTime: Number.POSITIVE_INFINITY,
};

const Basemap = memo(function Basemap({
  outlines,
  section,
}: {
  outlines: Outlines;
  section: MapSection;
}) {
  const line = { vectorEffect: "non-scaling-stroke", fillRule: "evenodd" } as const;
  return (
    <g transform={projectionOf(section).transform}>
      <path {...line} d={outlines.land} className="fill-map-land stroke-map-line" />
      <path {...line} d={outlines.rivers} className="fill-none stroke-map-line" />
      <path {...line} d={outlines.lakes} className="fill-map-water stroke-map-line" />
    </g>
  );
});

interface MarkerProps {
  place: MapPlace;
  section: MapSection;
  active: boolean;
  named: boolean;
  onSelect?: (key: string) => void;
}

/** Pin for an exact point, circle for a search area, only the name for a region or river. */
const Marker = memo(function Marker({ place, section, active, named, onSelect }: MarkerProps) {
  const { name } = place;
  const { width, height, position } = projectionOf(section);
  const { x, y } = position(place);
  const pin = hasPin(place);
  const label = labelOf(section, place);
  const { area } = label;
  const content = (
    <>
      <title>{name}</title>
      {area && (
        <svg
          aria-hidden="true"
          viewBox={`0 0 ${width} ${height}`}
          className="pointer-events-none size-full"
        >
          <ellipse
            cx={x * width}
            cy={y * height}
            {...area}
            vectorEffect="non-scaling-stroke"
            strokeDasharray="4 3"
            className={`fill-accent/15 stroke-accent ${active ? "stroke-2" : ""}`}
          />
        </svg>
      )}
      {onSelect && (
        <circle cx={percent(x)} cy={percent(y)} r={14} className="fill-transparent stroke-none" />
      )}
      {pin && (
        <circle
          cx={percent(x)}
          cy={percent(y)}
          r={active ? 8 : 5}
          className="fill-accent stroke-2 stroke-surface"
        />
      )}
      {!pin && !named && (
        <circle cx={percent(x)} cy={percent(y)} r={3} className="fill-none stroke-accent" />
      )}
      {named && (
        <text
          x={percent(x)}
          y={percent(label.y)}
          dx={label.dx}
          dy={area ? "1.1em" : "0.35em"}
          lang="en"
          textAnchor={label.anchor}
          paintOrder="stroke"
          strokeLinejoin="round"
          className={`fill-fg stroke-4 stroke-map-land text-sm ${pin ? "" : "italic"} ${active ? "font-semibold" : ""}`}
        >
          {name}
        </text>
      )}
    </>
  );
  if (!onSelect) return <g>{content}</g>;
  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key !== "Enter" && event.key !== " ") return;
    event.preventDefault();
    onSelect(place.key);
  };
  return (
    // biome-ignore lint/a11y/useSemanticElements: an SVG group cannot be a button element
    <g
      role="button"
      tabIndex={-1}
      aria-label={name}
      aria-pressed={active}
      onClick={() => onSelect(place.key)}
      onKeyDown={onKeyDown}
      className="cursor-pointer"
    >
      {content}
    </g>
  );
});

/** Own SVG map on Natural Earth outlines (roadmap 0048.4f); sends no request to another host. */
export function PlaceMap({ places, section, label, activeKey, onSelect }: PlaceMapProps) {
  const { t } = useTranslation();
  const { data: outlines, isError } = useQuery(outlinesQuery);
  const { width, height } = projectionOf(section);
  const box = useRef<HTMLDivElement>(null);
  const [mapWidth, setMapWidth] = useState(FIRST_WIDTH);
  useLayoutEffect(() => {
    const element = box.current;
    if (!element) return;
    const measure = () => setMapWidth(element.offsetWidth || FIRST_WIDTH);
    measure();
    if (typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  const shown = useMemo(
    () => places.filter((place) => isInSection(section, place)),
    [places, section],
  );
  const named = useMemo(
    () => namedPlaces(section, shown, mapWidth, activeKey),
    [section, shown, mapWidth, activeKey],
  );
  // the marked one is drawn last, above its neighbours
  const drawn = shown.toSorted((a, b) => Number(a.key === activeKey) - Number(b.key === activeKey));
  return (
    <div className={section === "israel" ? "max-w-xs" : undefined}>
      <div
        ref={box}
        aria-busy={!outlines && !isError}
        className="relative overflow-hidden rounded-md border border-border bg-map-water"
      >
        <svg aria-hidden="true" viewBox={`0 0 ${width} ${height}`} className="block w-full">
          {outlines && <Basemap outlines={outlines} section={section} />}
        </svg>
        <svg
          role={onSelect ? "group" : "img"}
          aria-label={label}
          className="absolute inset-0 size-full"
        >
          {drawn.map((place) => (
            <Marker
              key={place.key}
              place={place}
              section={section}
              active={place.key === activeKey}
              named={named.has(place.key)}
              onSelect={onSelect}
            />
          ))}
        </svg>
      </div>
      {isError && (
        <p role="alert" className="mt-1 text-sm text-fg-muted">
          {t("bible.place.mapError")}
        </p>
      )}
    </div>
  );
}
