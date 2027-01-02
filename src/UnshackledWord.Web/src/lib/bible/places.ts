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
