import type { PlaceLocation } from "./types";

/** Zoom of OpenStreetMap: a town for an exact point, the surroundings for a search area or a region. */
const ZOOM = { point: 13, settlement: 13, center: 9, region: 8 } as const;

/** The place on openstreetmap.org, with a marker only when the point is exact; nothing without a point. */
export function openStreetMapUrl({ longitude, latitude, pointKind }: PlaceLocation) {
  if (longitude === undefined || latitude === undefined || !pointKind) return undefined;
  const view = `#map=${ZOOM[pointKind]}/${latitude}/${longitude}`;
  const exact = pointKind === "point" || pointKind === "settlement";
  return `https://www.openstreetmap.org/${exact ? `?mlat=${latitude}&mlon=${longitude}` : ""}${view}`;
}

/** A place as the map needs it: one with a point. */
export interface MapPlace {
  key: string;
  name: string;
  longitude: number;
  latitude: number;
  pointKind: NonNullable<PlaceLocation["pointKind"]>;
  radiusMeters?: number;
}

export type MapSection = "israel" | "orient";

interface SectionBounds {
  west: number;
  south: number;
  east: number;
  north: number;
}

/** The fixed sections; the outlines reach one degree further (`scripts/build-basemap.py`). */
const SECTIONS: Record<MapSection, SectionBounds> = {
  israel: { west: 33.8, south: 30.2, east: 37, north: 33.9 },
  orient: { west: 7, south: 22, east: 55, north: 46 },
};

const METERS_PER_DEGREE = 111_320;
/** Drawing units of a section: 1/1000 degree of latitude, as in the outlines. */
const UNITS = 1000;

/** Smallest half axis of a circle as a share of the height, so that 200 m still show on the map. */
const MIN_RADIUS = 0.012;

const shorten = (latitude: number) => Math.cos((latitude * Math.PI) / 180);

/** How a section is drawn: longitudes are shortened as at its middle latitude. */
export function projectionOf(section: MapSection) {
  const { west, south, east, north } = SECTIONS[section];
  const scale = shorten((south + north) / 2);
  const width = (east - west) * scale * UNITS;
  const height = (north - south) * UNITS;
  return {
    width,
    height,
    /** SVG transform from the outlines (1/1000 degree, north up) to the drawing. */
    transform: `matrix(${scale} 0 0 -1 ${-west * scale * UNITS} ${north * UNITS})`,
    /** Position as a share of width and height (0 to 1 inside the section). */
    position: ({ longitude, latitude }: Pick<MapPlace, "longitude" | "latitude">) => ({
      x: (longitude - west) / (east - west),
      y: (north - latitude) / (north - south),
    }),
    /** Half axes of a circle on the ground, in drawing units. */
    radii: (latitude: number, meters: number) => {
      const ry = Math.max((meters / METERS_PER_DEGREE) * UNITS, height * MIN_RADIUS);
      return { rx: (ry * scale) / shorten(latitude), ry };
    },
  };
}

export function isInSection(section: MapSection, place: MapPlace) {
  const { west, south, east, north } = SECTIONS[section];
  const { longitude, latitude } = place;
  return longitude >= west && longitude <= east && latitude >= south && latitude <= north;
}

/** The smallest section that shows the place with its whole search area; nothing for places off the map (Spain, India). */
export function mapSectionOf(place: MapPlace): MapSection | undefined {
  const { west, south, east, north } = SECTIONS.israel;
  const reach = (place.radiusMeters ?? 0) / METERS_PER_DEGREE;
  const reachX = reach / shorten(place.latitude);
  const fitsIsrael =
    place.longitude - reachX >= west &&
    place.longitude + reachX <= east &&
    place.latitude - reach >= south &&
    place.latitude + reach <= north;
  if (fitsIsrael) return "israel";
  return isInSection("orient", place) ? "orient" : undefined;
}

/** The place for the map; nothing when its location has no point. */
export function toMapPlace(
  key: string,
  name: string,
  { longitude, latitude, pointKind, radiusMeters }: PlaceLocation,
): MapPlace | undefined {
  if (longitude === undefined || latitude === undefined || !pointKind) return undefined;
  return { key, name, longitude, latitude, pointKind, radiusMeters };
}

/** An exact place gets a pin; the others stand for an area. */
export const hasPin = ({ pointKind }: MapPlace) =>
  pointKind === "point" || pointKind === "settlement";

/** Where the name of a place stands: beside a pin, below a circle, in the middle of a region, away from the edges. */
export function labelOf(section: MapSection, place: MapPlace) {
  const { height, position, radii } = projectionOf(section);
  const { x, y } = position(place);
  const pin = hasPin(place);
  const end = x > 0.6;
  const area =
    place.pointKind === "center" && place.radiusMeters
      ? radii(place.latitude, place.radiusMeters)
      : undefined;
  return {
    area,
    x,
    y: area ? y + area.ry / height : y,
    dx: pin ? (end ? -12 : 12) : 0,
    /** Middle of the text below `y`, in lines. */
    down: area ? 0.75 : 0,
    anchor: (pin ? (end ? "end" : "start") : x > 0.8 ? "end" : x < 0.2 ? "start" : "middle") as
      | "start"
      | "middle"
      | "end",
  };
}

/** Generous size of the names (`text-sm`) in px; the real width is only known after drawing. */
const CHAR_WIDTH = 8;
const LINE_HEIGHT = 18;
const PIN_RADIUS = 7;

/**
 * The places whose names fit on a map of that width without covering another name or a pin: first the marked one, which
 * always has its name, then those with a pin, in the given order.
 */
export function namedPlaces(
  section: MapSection,
  places: readonly MapPlace[],
  mapWidth: number,
  activeKey?: string,
): ReadonlySet<string> {
  const { width, height } = projectionOf(section);
  const mapHeight = (mapWidth * height) / width;
  const pins = places.filter(hasPin).map((place) => {
    const { x, y } = labelOf(section, place);
    return { key: place.key, x: x * mapWidth, y: y * mapHeight };
  });
  const taken: { left: number; right: number; top: number; bottom: number }[] = [];
  const named = new Set<string>();
  const rank = (place: MapPlace) => (place.key === activeKey ? 0 : hasPin(place) ? 1 : 2);
  for (const place of places.toSorted((a, b) => rank(a) - rank(b))) {
    const label = labelOf(section, place);
    const textWidth = place.name.length * CHAR_WIDTH;
    const start = { start: 0, middle: 0.5, end: 1 }[label.anchor];
    const left = label.x * mapWidth + label.dx - start * textWidth;
    const middle = label.y * mapHeight + label.down * LINE_HEIGHT;
    const box = {
      left,
      right: left + textWidth,
      top: middle - LINE_HEIGHT / 2,
      bottom: middle + LINE_HEIGHT / 2,
    };
    const free =
      taken.every(
        (t) =>
          box.right <= t.left || box.left >= t.right || box.bottom <= t.top || box.top >= t.bottom,
      ) &&
      pins.every(
        (pin) =>
          pin.key === place.key ||
          pin.x + PIN_RADIUS <= box.left ||
          pin.x - PIN_RADIUS >= box.right ||
          pin.y + PIN_RADIUS <= box.top ||
          pin.y - PIN_RADIUS >= box.bottom,
      );
    if (place.key !== activeKey && !free) continue;
    named.add(place.key);
    taken.push(box);
  }
  return named;
}
