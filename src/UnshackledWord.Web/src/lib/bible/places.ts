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
